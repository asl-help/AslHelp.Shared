using System;
using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Security;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace AslHelp.Logging;

public partial class FileSink
{
    /// <summary>
    ///     Provides the writer thread that formats the queued events and writes them to the file.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         The constructor of the sink opens the file, and opens it a second time for writing only when reading is
    ///         refused. The writer counts, writes and trims its lines through that one stream, so no later open can fail
    ///         and drop lines. It encodes each line into a buffer of its own. It writes the buffer at the end of the file
    ///         once the queue is empty, once the buffer reaches 64 KB and before a trim.
    ///     </para>
    ///     <para>
    ///         The writer takes a named lock for the file once for the count of the lines at open and once for each
    ///         write with its trim, so the sinks of every process that write the file take turns. A file that is only
    ///         written to takes the lock for each write too. When the lock isn't free after 5 seconds, the writer writes
    ///         without the lock and skips the trim. Until it gets the lock again, it only checks the lock without
    ///         waiting. The writer keeps the end of the file after its own last write or trim. When a write finds the
    ///         end somewhere else, another sink wrote or trimmed the file, so the writer counts the lines of the file
    ///         again before it decides whether to trim. It does the same after a failed trim and after it took a lock
    ///         that a process that ended still had.
    ///     </para>
    /// </remarks>
    [SuppressMessage(
        "Reliability",
        "CA1001:Types that own disposable fields should be disposable",
        Justification = "The writer thread disposes the stream and the lock when it ends.")]
    private sealed partial class Writer(
        string path,
        Stream stream,
        int maxLines,
        int linesToErase,
        FileSinkOptions options,
        LogFormatter formatter,
        LogFormatter defaultFormatter)
    {
        private const int CopyBufferSize = 81920;

        // A burst is written once its bytes reach 64 KB, so a long burst doesn't keep growing the buffer.
        private const int FlushThreshold = 65536;

        private const int InitialPendingSize = 4096;

        // Bounds the wait for the lock, because a process that is suspended while it has the lock doesn't release it.
        private const int LockTimeoutMilliseconds = 5000;

        private static readonly byte[] _newLine = Encoding.UTF8.GetBytes(Environment.NewLine);

        // Set on the writer thread of every file sink, so no writer thread waits for a writer to stop, because that
        // writer can be waiting for it in turn.
        [ThreadStatic]
        private static bool _isWriterThread;

        // Only a stream that can seek and read is counted, trimmed and locked. A pipe or a file opened for writing
        // only is just written to.
        private readonly bool _canCount = stream.CanSeek && stream.CanRead;

        private readonly TaskCompletionSource<bool> _completed = new();

        // The default formatter escapes line breaks, so a line from it has no line breaks to count.
        private readonly bool _hasOwnFormatter = formatter != defaultFormatter;

        private readonly Mutex? _lock = stream.CanSeek ? OpenLock(path) : null;

        // The queue isn't disposed, because on .NET Framework an add that races the disposal can throw an exception
        // other than the one for a completed queue.
        private readonly BlockingCollection<LogEvent> _queue = options.QueueCapacity is int queueCapacity ? new(queueCapacity) : new();

        // In milliseconds, because `Task.Wait` takes a `TimeSpan` only up to `int.MaxValue` milliseconds.
        private readonly int _stopTimeout = ToMilliseconds(options.DisposeTimeout);

        private readonly Stream _stream = stream;

        // The events dropped by a failed format, by a full queue and by a failed write, since the last line that
        // reported them.
        private int _droppedFormat;
        private int _droppedQueue;
        private int _droppedWrite;

        // The end of the file after the last write or trim of this writer.
        private long _end;

        private volatile bool _isAbandoned;

        // Set when another sink can have changed the file since the writer counted its lines.
        private bool _isStale;

        private int _isStopping;

        // The number of lines in the file, counted by the line breaks of the text written to it and counted again
        // when the count is stale.
        private int _lines;

        // Set when a wait for the lock timed out, and cleared when the writer gets the lock again.
        private bool _lockTimedOut;

        private byte[] _pending = new byte[InitialPendingSize];
        private int _pendingLength;

        // The counts in the report lines that are in the buffer, which go back to the counters when the buffer is lost.
        private int _reportedFormat;
        private int _reportedQueue;
        private int _reportedWrite;

        // The number of events and the number of lines in the buffer.
        private int _unflushed;
        private int _unflushedLines;

        // Created on the first count or trim and shared by both, because a trim can follow every line.
        private byte[] CopyBuffer => field ??= new byte[CopyBufferSize];

        public void Enqueue(in LogEvent logEvent)
        {
            if (Volatile.Read(ref _isStopping) != 0)
            {
                return;
            }

            try
            {
                if (!_queue.TryAdd(logEvent))
                {
                    _ = Interlocked.Increment(ref _droppedQueue);
                }
            }
            // The writer can stop between the check and the add, which drops the event.
            catch (InvalidOperationException) { }
        }

        /// <summary>
        ///     Stops taking events and waits up to the dispose timeout for the queued ones to reach the file.
        /// </summary>
        /// <remarks>
        ///     Every call off a writer thread waits, also a second one. After the wait, the writer writes nothing more
        ///     and closes the file.
        /// </remarks>
        public void Stop()
        {
            if (Interlocked.Exchange(ref _isStopping, 1) == 0)
            {
                _queue.CompleteAdding();
            }

            if (!_isWriterThread && !_completed.Task.Wait(_stopTimeout))
            {
                _isAbandoned = true;
            }
        }

        public void Run()
        {
            _isWriterThread = true;

            try
            {
                _lines = Open();

                foreach (var logEvent in _queue.GetConsumingEnumerable())
                {
                    if (_isAbandoned)
                    {
                        break;
                    }

                    WriteDroppedCount();
                    Write(logEvent);

                    // Writes the buffer once the queue is empty, so a burst of lines reaches the disk in one write.
                    if (_queue.Count == 0 && !_isAbandoned)
                    {
                        _ = Flush();
                    }
                }

                // The writer writes nothing after the sink stopped waiting for it, because a new sink for the same file
                // can be writing by then.
                if (!_isAbandoned)
                {
                    WriteDroppedCount();
                    _ = Flush();
                }
            }
            finally
            {
                try
                {
                    Close();
                }
                finally
                {
                    // Completes the queue and the task even when the loop threw, so a later write drops its event and a
                    // wait in Stop returns.
                    _ = Interlocked.Exchange(ref _isStopping, 1);
                    _queue.CompleteAdding();
                    _ = _completed.TrySetResult(true);
                    _isWriterThread = false;
                }
            }
        }

        // Returns `Timeout.Infinite` for `Timeout.InfiniteTimeSpan` and for a timeout past `int.MaxValue` milliseconds,
        // which is more than 24 days.
        private static int ToMilliseconds(TimeSpan timeout)
        {
            double milliseconds = timeout.TotalMilliseconds;

            return milliseconds > int.MaxValue ? Timeout.Infinite : (int)milliseconds;
        }

        private static bool IsWriteFailure(Exception e)
        {
            return e is IOException or UnauthorizedAccessException or NotSupportedException or SecurityException;
        }

        // Returns false when the formatter throws, whatever it throws, or returns null.
        [SuppressMessage(
            "Design",
            "CA1031:Do not catch general exception types",
            Justification = "The writer thread outlives a formatter of the caller's that throws, whatever it throws.")]
        private static bool TryFormat(LogFormatter formatter, in LogEvent logEvent, [NotNullWhen(true)] out string? line)
        {
            try
            {
                line = formatter(in logEvent);
                return line is not null;
            }
            catch (Exception)
            {
                line = null;
                return false;
            }
        }

        private static int CountLineBreaks(string text)
        {
            int count = 0;
            int index = -1;

            while ((index = text.IndexOf('\n', index + 1)) >= 0)
            {
                count++;
            }

            return count;
        }

        // Counts the lines of the file inside the lock. Returns 0 when the file can't be read, because a late first trim
        // is better than a writer that doesn't start.
        private int Open()
        {
            if (!_canCount)
            {
                return 0;
            }

            bool hasLock = TryEnterLock();

            try
            {
                return Count();
            }
            finally
            {
                if (hasLock)
                {
                    ExitLock();
                }
            }
        }

        // Writes one line with the number of events dropped since the last such line. The counts stay in the report
        // fields until the line reaches the file, so a failed write puts them back.
        private void WriteDroppedCount()
        {
            if (Volatile.Read(ref _droppedQueue) == 0 && Volatile.Read(ref _droppedWrite) == 0 && Volatile.Read(ref _droppedFormat) == 0)
            {
                return;
            }

            int queueFull = Interlocked.Exchange(ref _droppedQueue, 0);
            int failedWrite = Interlocked.Exchange(ref _droppedWrite, 0);
            int failedFormat = Interlocked.Exchange(ref _droppedFormat, 0);

            string message = SR.FormatLogLinesDropped(queueFull + failedWrite + failedFormat, queueFull, failedWrite, failedFormat);
            LogEvent report = new(LogLevel.Warning, message, "", "", 0);

            if (!TryFormatWithFallback(report, out string? line, out bool hasLineBreaks))
            {
                RestoreCounts(queueFull, failedWrite, failedFormat);
                return;
            }

            _reportedQueue += queueFull;
            _reportedWrite += failedWrite;
            _reportedFormat += failedFormat;

            AddLines(Append(line, hasLineBreaks));
        }

        // Counts the event as dropped when both formatters throw for it.
        private void Write(in LogEvent logEvent)
        {
            if (!TryFormatWithFallback(logEvent, out string? line, out bool hasLineBreaks))
            {
                _ = Interlocked.Increment(ref _droppedFormat);
                return;
            }

            _unflushed++;
            AddLines(Append(line, hasLineBreaks));
        }

        // Formats the event with the default formatter when the formatter throws, so the line isn't lost. Only a line
        // from the formatter of the caller can have line breaks.
        private bool TryFormatWithFallback(in LogEvent logEvent, [NotNullWhen(true)] out string? line, out bool hasLineBreaks)
        {
            if (TryFormat(formatter, logEvent, out line))
            {
                hasLineBreaks = _hasOwnFormatter;
                return true;
            }

            hasLineBreaks = false;
            return TryFormat(defaultFormatter, logEvent, out line);
        }

        // Writes the buffer once it reaches 64 KB or the file has too many lines, and the write trims the file when it
        // has the lock and could count the lines.
        private void AddLines(int lines)
        {
            _unflushedLines += lines;
            _lines += lines;

            if ((_canCount && _lines > maxLines) || _pendingLength >= FlushThreshold)
            {
                _ = Flush();
            }
        }

        // Encodes the line and a line break into the buffer. Returns the number of lines that adds to the file.
        private int Append(string line, bool hasLineBreaks)
        {
            // Counts the bytes only when the most the line can take doesn't fit, because that takes a pass of its own.
            if (Encoding.UTF8.GetMaxByteCount(line.Length) > _pending.Length - _pendingLength - _newLine.Length)
            {
                EnsurePending(Encoding.UTF8.GetByteCount(line) + _newLine.Length);
            }

            _pendingLength += Encoding.UTF8.GetBytes(line, 0, line.Length, _pending, _pendingLength);

            Buffer.BlockCopy(_newLine, 0, _pending, _pendingLength, _newLine.Length);
            _pendingLength += _newLine.Length;

            return hasLineBreaks ? CountLineBreaks(line) + 1 : 1;
        }

        private void EnsurePending(int count)
        {
            int needed = _pendingLength + count;

            if (needed > _pending.Length)
            {
                Array.Resize(ref _pending, Math.Max(needed, _pending.Length * 2));
            }
        }

        // Writes the buffer at the end of the file, then trims the file when it has too many lines, all inside 1 take
        // of the lock. Returns false when the write fails, after it counts the events in the buffer as dropped. Also
        // returns false when the sink stopped waiting for the writer, without writing, dropping or counting anything.
        private bool Flush()
        {
            if (_pendingLength == 0)
            {
                return true;
            }

            bool hasLock = TryEnterLock();

            try
            {
                // The sink can stop waiting for the writer while the writer waits for the lock.
                if (_isAbandoned)
                {
                    return false;
                }

                if (!_canCount)
                {
                    return WriteOnly();
                }

                if (!WriteAtEnd(hasLock))
                {
                    return false;
                }

                // Skips the trim without the lock, because another sink can be writing the file.
                if (hasLock || _lock is null)
                {
                    TrimIfDue();
                }

                return true;
            }
            finally
            {
                if (hasLock)
                {
                    ExitLock();
                }
            }
        }

        // Writes the buffer at the end of a stream that is only written to.
        private bool WriteOnly()
        {
            try
            {
                if (_stream.CanSeek)
                {
                    _ = _stream.Seek(0, SeekOrigin.End);
                }

                _stream.Write(_pending, 0, _pendingLength);
            }
            catch (Exception e) when (IsWriteFailure(e))
            {
                DropUnflushed(-1);
                return false;
            }

            ClearPending();
            return true;
        }

        // Writes the buffer at the end of the file. Marks the count as stale when the end isn't where the last write or
        // trim of this writer left it, because another sink changed the file then.
        private bool WriteAtEnd(bool hasLock)
        {
            long end = -1;

            try
            {
                end = _stream.Seek(0, SeekOrigin.End);

                if (end != _end)
                {
                    _isStale = true;
                }

                // An empty file has only the lines of this buffer.
                if (end == 0)
                {
                    _lines = _unflushedLines;
                    _isStale = false;
                }

                _stream.Write(_pending, 0, _pendingLength);
                _end = end + _pendingLength;
            }
            catch (Exception e) when (IsWriteFailure(e))
            {
                // Without the lock, the owner of the lock can have appended lines after the failed write, so the
                // writer doesn't cut the file back and counts the lines again later.
                if (hasLock || _lock is null)
                {
                    DropUnflushed(end);
                }
                else
                {
                    DropUnflushed(-1);
                    _isStale = true;
                }

                return false;
            }

            ClearPending();
            return true;
        }

        // Counts the events in the buffer as dropped and puts the counts of its report lines back, so the next line
        // reports them. When `end` isn't negative, it cuts the file back to it, so no torn line of the failed write
        // stays. Only a write that counts the file and has the lock passes an end.
        private void DropUnflushed(long end)
        {
            _ = Interlocked.Add(ref _droppedWrite, _unflushed);
            RestoreCounts(_reportedQueue, _reportedWrite, _reportedFormat);

            _lines -= _unflushedLines;
            ClearPending();

            if (end < 0)
            {
                return;
            }

            try
            {
                _stream.SetLength(end);
                _end = end;
            }
            catch (Exception e) when (IsWriteFailure(e))
            {
                _isStale = true;
            }
        }

        // Starts the buffer over, with the size of 1 burst again after a large line, so 1 large line doesn't keep its
        // memory and the next one doesn't grow it from the start.
        private void ClearPending()
        {
            _pendingLength = 0;
            _unflushed = 0;
            _unflushedLines = 0;
            _reportedQueue = 0;
            _reportedWrite = 0;
            _reportedFormat = 0;

            if (_pending.Length > FlushThreshold * 2)
            {
                _pending = new byte[FlushThreshold];
            }
        }

        private void RestoreCounts(int queueFull, int failedWrite, int failedFormat)
        {
            _ = Interlocked.Add(ref _droppedQueue, queueFull);
            _ = Interlocked.Add(ref _droppedWrite, failedWrite);
            _ = Interlocked.Add(ref _droppedFormat, failedFormat);
        }

        private void Close()
        {
            try
            {
                _stream.Dispose();
            }
            catch (Exception e) when (IsWriteFailure(e)) { }
            finally
            {
                _lock?.Dispose();
            }
        }
    }
}
