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
        LogFormatter reportFormatter)
    {
        private const int CopyBufferSize = 81920;

        // Flushes at 64 KB, so a long burst doesn't keep growing the buffer.
        private const int FlushThreshold = 65536;

        private const int InitialPendingSize = 4096;

        // Bounds the wait for the lock, because a process that is suspended while it has the lock doesn't release it.
        private const int LockTimeoutMilliseconds = 5000;

        private static readonly byte[] _newLine = Encoding.UTF8.GetBytes(Environment.NewLine);

        private readonly TaskCompletionSource<bool> _completed = new();

        private readonly Mutex? _lock = OpenLock(path);

        // Never disposed, because on .NET Framework an add during the disposal can throw an exception that `Enqueue` doesn't catch.
        private readonly BlockingCollection<LogEvent> _queue = options.QueueCapacity is int queueCapacity ? new(queueCapacity) : new();

        private readonly int _stopTimeout = ToMilliseconds(options.DisposeTimeout);

        // Never opened again, because lines would be dropped if that failed.
        private readonly Stream _stream = stream;

        // Counted since the last report line.
        private int _droppedFormat;
        private int _droppedQueue;
        private int _droppedWrite;

        // The end of the file after the last write or trim of this writer.
        private long _end;

        private volatile bool _isAbandoned;

        // Set when `_lines` can be wrong, such as after a failed write or a write of another sink.
        private bool _isStale;

        private int _isStopping;

        // Includes the lines that are still in the buffer.
        private int _lines;

        private bool _lockTimedOut;

        private byte[] _pending = new byte[InitialPendingSize];
        private int _pendingLength;

        // Kept until the report line is written, because a failed write adds the counts back for the next report line.
        private int _reportedFormat;
        private int _reportedQueue;
        private int _reportedWrite;

        // The events and the lines in the buffer.
        private int _unflushed;
        private int _unflushedLines;

        // Reused, because a trim can follow every line.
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
            // Drops the event, because the writer can stop between the check and the add.
            catch (InvalidOperationException) { }
        }

        /// <summary>
        ///     Stops taking events and waits up to the dispose timeout for the queued ones to reach the file.
        /// </summary>
        public void Stop()
        {
            if (Interlocked.Exchange(ref _isStopping, 1) == 0)
            {
                _queue.CompleteAdding();
            }

            if (!_completed.Task.Wait(_stopTimeout))
            {
                _isAbandoned = true;
            }
        }

        public void Run()
        {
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
                        Flush();
                    }
                }

                // Doesn't start a write after `Stop` timed out, because `Dispose` has returned and the caller can be using the file.
                if (!_isAbandoned)
                {
                    WriteDroppedCount();
                    Flush();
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
                    // Runs even when the loop threw, so a later write drops its event and a wait in `Stop` returns.
                    _ = Interlocked.Exchange(ref _isStopping, 1);
                    _queue.CompleteAdding();
                    _ = _completed.TrySetResult(true);
                }
            }
        }

        // Returns `Timeout.Infinite` past `int.MaxValue` milliseconds, because `Task.Wait` throws for a longer timeout.
        private static int ToMilliseconds(TimeSpan timeout)
        {
            double milliseconds = timeout.TotalMilliseconds;

            return milliseconds > int.MaxValue ? Timeout.Infinite : (int)milliseconds;
        }

        private static bool IsWriteFailure(Exception e)
        {
            return e is IOException or UnauthorizedAccessException or NotSupportedException or SecurityException;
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

        // Counts the lines of the file inside the lock, because another sink can be trimming it.
        private int Open()
        {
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

        private void WriteDroppedCount()
        {
            if (Volatile.Read(ref _droppedQueue) == 0 && Volatile.Read(ref _droppedWrite) == 0 && Volatile.Read(ref _droppedFormat) == 0)
            {
                return;
            }

            int queueFull = Interlocked.Exchange(ref _droppedQueue, 0);
            int failedWrite = Interlocked.Exchange(ref _droppedWrite, 0);
            int failedFormat = Interlocked.Exchange(ref _droppedFormat, 0);

            _reportedQueue += queueFull;
            _reportedWrite += failedWrite;
            _reportedFormat += failedFormat;

            string message = SR.FormatLogLinesDropped(queueFull + failedWrite + failedFormat, queueFull, failedWrite, failedFormat);
            LogEvent report = new(LogLevel.Warning, message, "", "", 0);

            // Uses the default format, because the formatter of the caller can be the reason for the drops.
            Append(reportFormatter(report));
        }

        private void Write(in LogEvent logEvent)
        {
            if (!TryFormat(logEvent, out string? line))
            {
                _ = Interlocked.Increment(ref _droppedFormat);
                return;
            }

            _unflushed++;
            Append(line);
        }

        [SuppressMessage(
            "Design",
            "CA1031:Do not catch general exception types",
            Justification = "The writer thread outlives a formatter of the caller's that throws, whatever it throws.")]
        private bool TryFormat(in LogEvent logEvent, [NotNullWhen(true)] out string? line)
        {
            try
            {
                line = formatter(in logEvent);

                // Checks for `null`, because a formatter from code without nullable annotations can return it.
                return line is not null;
            }
            catch (Exception)
            {
                line = null;
                return false;
            }
        }

        private void Append(string line)
        {
            // Only counts the bytes when the line might not fit, because counting takes an extra pass over the line.
            if (Encoding.UTF8.GetMaxByteCount(line.Length) > _pending.Length - _pendingLength - _newLine.Length)
            {
                EnsurePending(Encoding.UTF8.GetByteCount(line) + _newLine.Length);
            }

            _pendingLength += Encoding.UTF8.GetBytes(line, 0, line.Length, _pending, _pendingLength);

            Buffer.BlockCopy(_newLine, 0, _pending, _pendingLength, _newLine.Length);
            _pendingLength += _newLine.Length;

            // Counts the line breaks in the line, because the formatter of the caller can write some.
            int lines = CountLineBreaks(line) + 1;

            _unflushedLines += lines;
            _lines += lines;

            // Flushes past `maxLines`, because `Flush` also trims the file.
            if (_lines > maxLines || _pendingLength >= FlushThreshold)
            {
                Flush();
            }
        }

        private void EnsurePending(int count)
        {
            int needed = _pendingLength + count;

            if (needed > _pending.Length)
            {
                Array.Resize(ref _pending, Math.Max(needed, _pending.Length * 2));
            }
        }

        private void Flush()
        {
            if (_pendingLength == 0)
            {
                return;
            }

            // Takes the lock once for the write and the trim, because another sink could change the file between them.
            bool hasLock = TryEnterLock();

            try
            {
                // Checks again, because `Stop` can time out while the writer waits for the lock.
                if (_isAbandoned)
                {
                    return;
                }

                // Skips the trim while another sink has the lock, because that sink can be writing the file.
                // Trims when there is no lock, because the file would never be trimmed otherwise.
                if (WriteAtEnd() && (hasLock || _lock is null))
                {
                    TrimIfDue();
                }
            }
            finally
            {
                if (hasLock)
                {
                    ExitLock();
                }
            }
        }

        private bool WriteAtEnd()
        {
            try
            {
                long end = _stream.Seek(0, SeekOrigin.End);

                // Marks the count as stale, because another sink wrote or trimmed the file.
                if (end != _end)
                {
                    _isStale = true;
                }

                // Clears the stale mark, because an empty file only gets the lines of the buffer.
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
                _ = Interlocked.Add(ref _droppedWrite, _unflushed);
                RestoreCounts();
                ClearPending();

                // Marks the count as stale, because a part of the buffer can have reached the file.
                _isStale = true;

                return false;
            }

            ClearPending();
            return true;
        }

        private void ClearPending()
        {
            _pendingLength = 0;
            _unflushed = 0;
            _unflushedLines = 0;
            _reportedQueue = 0;
            _reportedWrite = 0;
            _reportedFormat = 0;

            // Shrinks the buffer to the size of 1 burst, so a large line doesn't keep its memory.
            if (_pending.Length > FlushThreshold * 2)
            {
                _pending = new byte[FlushThreshold];
            }
        }

        private void RestoreCounts()
        {
            _ = Interlocked.Add(ref _droppedQueue, _reportedQueue);
            _ = Interlocked.Add(ref _droppedWrite, _reportedWrite);
            _ = Interlocked.Add(ref _droppedFormat, _reportedFormat);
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
