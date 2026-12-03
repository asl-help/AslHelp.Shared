using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Runtime.InteropServices;
using System.Security;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace AslHelp.Logging;

public partial class FileSink
{
    private const string LockNamePrefix = "AslHelp.Logging.FileSink.";

    // Returns the name of the lock that every sink for the file shares, without the `Global\` scope. It hashes the
    // path, because a lock name is shorter than a path and can't have every character of one. The path is folded to
    // upper case on Windows and macOS, because their file systems compare names without case by default. Linux
    // compares names with case, so the path stays as it is there. Only letter case is folded, so 2 spellings of 1 file
    // through a link, a `subst` drive or a UNC path against a drive letter get 2 locks.
    internal static string GetLockName(string path)
    {
        if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows) || RuntimeInformation.IsOSPlatform(OSPlatform.OSX))
        {
            path = path.ToUpperInvariant();
        }

        using var sha256 = SHA256.Create();
        byte[] hash = sha256.ComputeHash(Encoding.UTF8.GetBytes(path));

        StringBuilder name = new(LockNamePrefix, LockNamePrefix.Length + (hash.Length * 2));

        foreach (byte b in hash)
        {
            _ = name.Append(b.ToString("x2", System.Globalization.CultureInfo.InvariantCulture));
        }

        return name.ToString();
    }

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
    ///         written to takes the lock for each write too. After the lock timeout, the writer writes without the lock,
    ///         skips the trim and only checks the lock without waiting until it gets the lock again. Once the sink is
    ///         stopping, a wait for the lock ends after half the dispose timeout, so the writer still has time to write
    ///         its lines without the lock. The writer keeps the end of the file after its own last
    ///         write or trim. When a write finds the end somewhere else, another sink wrote or trimmed the file, so the
    ///         writer counts the lines of the file again before it decides whether to trim. It does the same after a
    ///         failed trim and after it took a lock that a process that ended still had.
    ///     </para>
    /// </remarks>
    [SuppressMessage(
        "Reliability",
        "CA1001:Types that own disposable fields should be disposable",
        Justification = "The writer thread disposes the stream and the lock when it ends.")]
    private sealed class Writer(
        string path,
        Stream stream,
        EncodedText text,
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

        // How often a wait for the lock checks whether the sink stopped waiting for the writer.
        private const int LockPollMilliseconds = 100;

        // The byte order marks a file can start with, by the length of a code unit. UTF-32 LE starts with the bytes of
        // UTF-16 LE, so only the marks that fit the encoding of the sink are compared.
        private static readonly byte[][] _utf16ByteOrderMarks = [[0xFF, 0xFE], [0xFE, 0xFF]];
        private static readonly byte[][] _utf32ByteOrderMarks = [[0xFF, 0xFE, 0x00, 0x00], [0x00, 0x00, 0xFE, 0xFF]];
        private static readonly byte[][] _utf8ByteOrderMarks = [[0xEF, 0xBB, 0xBF]];

        // Set on the writer thread of every file sink, so no writer thread waits for room in a queue or for a writer
        // to stop, because that writer can be waiting for it in turn.
        [ThreadStatic]
        private static bool _isWriterThread;

        // Only a stream that can seek and read is counted, trimmed and locked. A pipe or a file opened for writing
        // only is just written to.
        private readonly bool _canCount = stream.CanSeek && stream.CanRead;

        private readonly TaskCompletionSource<bool> _completed = new();
        private readonly Encoding _encoding = text.Encoding;
        private readonly FileSinkFullMode _fullMode = options.FullMode;

        // The default formatter escapes line breaks, so a line from it has no line breaks to count.
        private readonly bool _hasOwnFormatter = formatter != defaultFormatter;

        // The bytes of "\n" in the encoding. They are 1 code unit long in UTF-16 and UTF-32 and 1 byte long in the
        // encodings that write ASCII as single bytes, so a scan compares at every multiple of their length.
        private readonly byte[] _lineBreak = text.LineBreak;

        private readonly Mutex? _lock = stream.CanSeek ? OpenLock(path) : null;
        private readonly int _lockTimeout = ToMilliseconds(options.LockTimeout);
        private readonly byte[] _newLine = text.NewLine;
        private readonly byte[] _preamble = text.Preamble;

        // The queue isn't disposed, because on .NET Framework an add that races the disposal can throw an exception
        // other than the one for a completed queue.
        private readonly BlockingCollection<LogEvent> _queue = options.QueueCapacity is int queueCapacity ? new(queueCapacity) : new();

        // In milliseconds, because `Task.Wait` takes a `TimeSpan` only up to `int.MaxValue` milliseconds.
        private readonly int _stopTimeout = ToMilliseconds(options.DisposeTimeout);

        private readonly Stream _stream = stream;

        // Where the lines of the file start, after the byte order mark the file starts with.
        private long _contentStart;

        // The events dropped by a failed format, by a full queue and by a failed write or encoding, since the last
        // line that reported them.
        private int _droppedFormat;
        private int _droppedQueue;
        private int _droppedWrite;

        // The end of the file after the last write or trim of this writer.
        private long _end;

        private bool _hasWritten;
        private volatile bool _isAbandoned;

        // Set when another sink can have changed the file since the writer counted its lines.
        private bool _isStale;

        private int _isStopping;

        // Set when a wait for the lock timed out, and cleared when the writer gets the lock again.
        private bool _lockTimedOut;

        // The number of lines in the file, counted by the line breaks of the text written to it and counted again
        // when the count is stale.
        private int _lines;

        private byte[] _pending = new byte[InitialPendingSize];
        private int _pendingLength;

        // The counts in the report lines that are in the buffer, which go back to the counters when the buffer is lost.
        private int _reportedFormat;
        private int _reportedQueue;
        private int _reportedWrite;

        // The timestamp of the first call to Stop, or 0 before it.
        private long _stopStarted;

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
                if (_fullMode == FileSinkFullMode.Wait && !_isWriterThread)
                {
                    _queue.Add(logEvent);
                }
                else if (!_queue.TryAdd(logEvent))
                {
                    _ = Interlocked.Increment(ref _droppedQueue);
                }
            }
            // The writer can stop between the check and the add. Stopping also releases an add that waits for room.
            // Both drop the event.
            catch (InvalidOperationException) { }
        }

        /// <summary>
        ///     Stops taking events and waits up to the dispose timeout for the queued ones to reach the file.
        /// </summary>
        /// <remarks>
        ///     Completing the queue releases every write that waits for room. Every call off a writer thread waits,
        ///     also a second one. After the wait, the writer writes nothing more and closes the file.
        /// </remarks>
        public void Stop()
        {
            _ = Interlocked.CompareExchange(ref _stopStarted, Stopwatch.GetTimestamp(), 0);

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
                    // Completes the queue and the task even when the loop threw, so no write waits for room forever and
                    // a wait in Stop returns.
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

        // Opens the lock that every sink for the file shares. It tries the global name first, so the processes of every
        // session share the lock. When that is refused, it opens the plain name, a lock that only the processes of this
        // session share. Only when both fail, such as when another user created both, does the writer work without a
        // lock.
        private static Mutex? OpenLock(string path)
        {
            string name = GetLockName(path);

            foreach (string scopedName in (ReadOnlySpan<string>)["Global\\" + name, name])
            {
                try
                {
                    return new Mutex(initiallyOwned: false, scopedName);
                }
                catch (Exception e) when (e is UnauthorizedAccessException or IOException or WaitHandleCannotBeOpenedException or ArgumentException or PlatformNotSupportedException)
                {
                }
            }

            return null;
        }

        private static bool IsWriteFailure(Exception e)
        {
            return e is IOException or UnauthorizedAccessException or NotSupportedException or SecurityException;
        }

        // Returns false when the formatter throws, whatever it throws.
        [SuppressMessage(
            "Design",
            "CA1031:Do not catch general exception types",
            Justification = "The writer thread outlives a formatter of the caller's that throws, whatever it throws.")]
        private static bool TryFormat(LogFormatter formatter, in LogEvent logEvent, [NotNullWhen(true)] out string? line)
        {
            try
            {
                line = formatter(in logEvent);
                return true;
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

        // Finds where the content starts and counts its lines, inside the lock. Returns 0 when the file can't be read,
        // so the first trim comes late and the writer still starts.
        private int Open()
        {
            if (!_canCount || !TryEnterLock(out bool hasLock))
            {
                return 0;
            }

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

        // Reads the start of the content and counts the lines of the file. Leaves the count stale and returns the old
        // count when the file can't be read.
        private int Count()
        {
            try
            {
                _contentStart = FindContentStart();
                _ = FindLineStart(FindScanStart(), int.MaxValue, out int lines);

                _end = _stream.Length;
                _isStale = false;

                return lines;
            }
            catch (Exception e) when (IsWriteFailure(e))
            {
                _isStale = true;
                return _lines;
            }
        }

        // Returns the length of the preamble for an empty file, because the first write starts it with the preamble.
        // For a file with content, it returns the length of the preamble or the byte order mark the file starts with.
        // A file that has content without either doesn't get one.
        private long FindContentStart()
        {
            if (_stream.Length == 0)
            {
                return _preamble.Length;
            }

            byte[] buffer = CopyBuffer;
            int wanted = Math.Max(4, _preamble.Length);
            int filled = 0;
            int read;

            _stream.Position = 0;

            while (filled < wanted && (read = _stream.Read(buffer, filled, wanted - filled)) > 0)
            {
                filled += read;
            }

            var head = new ReadOnlySpan<byte>(buffer, 0, filled);

            if (_preamble.Length > 0 && head.StartsWith(_preamble))
            {
                return _preamble.Length;
            }

            byte[][] byteOrderMarks = _lineBreak.Length switch
            {
                1 => _utf8ByteOrderMarks,
                2 => _utf16ByteOrderMarks,
                4 => _utf32ByteOrderMarks,
                _ => [],
            };

            foreach (byte[] byteOrderMark in byteOrderMarks)
            {
                if (head.StartsWith(byteOrderMark))
                {
                    return byteOrderMark.Length;
                }
            }

            return 0;
        }

        // Returns where a scan for line breaks starts, so it compares at the code units the sink appends. Bytes that
        // aren't a whole code unit, such as the end of a file in another encoding, sit before it, and the first trim
        // erases them with the oldest lines.
        private long FindScanStart()
        {
            if (_lineBreak.Length <= 1)
            {
                return _contentStart;
            }

            long length = _stream.Length;

            return length <= _contentStart ? _contentStart : _contentStart + ((length - _contentStart) % _lineBreak.Length);
        }

        // Finds where the line after the first `count` lines from `start` starts, or the end of the file when it has
        // fewer lines. An encoding that writes no bytes for a line break leaves no lines to find.
        private long FindLineStart(long start, int count, out int found)
        {
            found = 0;

            if (_lineBreak.Length == 0)
            {
                return _stream.Length;
            }

            byte[] buffer = CopyBuffer;
            LineBreakScanner scanner = new(_lineBreak);
            long position = start;
            int read;

            _stream.Position = start;

            while ((read = _stream.Read(buffer, 0, buffer.Length)) > 0)
            {
                found += scanner.Scan(new ReadOnlySpan<byte>(buffer, 0, read), count - found, out int end);

                if (found == count)
                {
                    return position + end;
                }

                position += read;
            }

            return position;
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

            if (!TryFormatWithFallback(report, out string? line, out bool hasLineBreaks) || !TryAppend(line, hasLineBreaks, out int lines))
            {
                RestoreCounts(queueFull, failedWrite, failedFormat);
                return;
            }

            _reportedQueue += queueFull;
            _reportedWrite += failedWrite;
            _reportedFormat += failedFormat;

            AddLines(lines);
        }

        // Counts the event as dropped when both formatters throw for it or the encoding throws for the line.
        private void Write(in LogEvent logEvent)
        {
            if (!TryFormatWithFallback(logEvent, out string? line, out bool hasLineBreaks))
            {
                _ = Interlocked.Increment(ref _droppedFormat);
                return;
            }

            if (!TryAppend(line, hasLineBreaks, out int lines))
            {
                _ = Interlocked.Increment(ref _droppedWrite);
                return;
            }

            _unflushed++;
            AddLines(lines);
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
        // has the lock and could count the lines. After the lock timed out, too many lines don't start a write, so the
        // writer doesn't check the lock for every line.
        private void AddLines(int lines)
        {
            _unflushedLines += lines;
            _lines += lines;

            if ((_canCount && !_lockTimedOut && _lines > maxLines) || _pendingLength >= FlushThreshold)
            {
                _ = Flush();
            }
        }

        // Encodes the line and a line break into the buffer and returns the number of lines that adds to the file.
        // Returns false when the encoding throws for the line, which leaves the buffer as it was.
        [SuppressMessage(
            "Design",
            "CA1031:Do not catch general exception types",
            Justification = "The writer thread outlives an encoding of the caller's that throws, whatever it throws.")]
        private bool TryAppend(string line, bool hasLineBreaks, out int lines)
        {
            try
            {
                // Counts the bytes only when the most the line can take doesn't fit, because that takes a pass of its own.
                if (_encoding.GetMaxByteCount(line.Length) > _pending.Length - _pendingLength - _newLine.Length)
                {
                    EnsurePending(_encoding.GetByteCount(line) + _newLine.Length);
                }

                _pendingLength += _encoding.GetBytes(line, 0, line.Length, _pending, _pendingLength);
            }
            catch (Exception)
            {
                lines = 0;
                return false;
            }

            Buffer.BlockCopy(_newLine, 0, _pending, _pendingLength, _newLine.Length);
            _pendingLength += _newLine.Length;

            lines = _lineBreak.Length == 0 ? 0 : (hasLineBreaks ? CountLineBreaks(line) : 0) + 1;
            return true;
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

            if (!TryEnterLock(out bool hasLock))
            {
                return false;
            }

            try
            {
                if (!_canCount)
                {
                    return WriteOnly();
                }

                if (!WriteAtEnd(hasLock))
                {
                    return false;
                }

                // Without the lock after the lock timeout, the writer skips the trim, because another sink can be
                // writing the file.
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

        // Writes the buffer at the end of a stream that is only written to, with the preamble before the first write.
        private bool WriteOnly()
        {
            try
            {
                bool isEmpty = _stream.CanSeek ? _stream.Seek(0, SeekOrigin.End) == 0 : !_hasWritten;

                if (isEmpty)
                {
                    _stream.Write(_preamble, 0, _preamble.Length);
                }

                // Set right after the preamble, so a failed write of the buffer doesn't make the next write repeat it.
                _hasWritten = true;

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

        // Writes the buffer at the end of the file, with the preamble first when the file is empty. When the end isn't
        // where the last write or trim of this writer left it, another sink changed the file, so the count is stale.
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
                    _stream.Write(_preamble, 0, _preamble.Length);
                    _contentStart = _preamble.Length;
                    _lines = _unflushedLines;
                    _isStale = false;
                }

                _stream.Write(_pending, 0, _pendingLength);
                _end = (end == 0 ? _preamble.Length : end) + _pendingLength;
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

        // Waits for the lock of the file until the lock deadline. Returns false when the sink stopped waiting for the
        // writer, which then writes nothing. Otherwise returns true and sets `hasLock` to whether the writer has the
        // lock. Without a lock object or after the deadline, the writer goes on without the lock. After a timeout, it
        // only checks the lock without waiting until it gets the lock again. A lock that a process that ended still
        // had counts as taken, and it makes the count stale, because that process can have left the file half written.
        private bool TryEnterLock(out bool hasLock)
        {
            hasLock = false;

            if (_lock is null)
            {
                return !_isAbandoned;
            }

            // Checks the lock without waiting first, so a free lock costs no timing.
            if (!TryWaitForLock(0))
            {
                if (_lockTimedOut)
                {
                    return !_isAbandoned;
                }

                long start = Stopwatch.GetTimestamp();

                while (true)
                {
                    long remaining = FindLockDeadline(start) - Stopwatch.GetTimestamp();

                    if (remaining <= 0)
                    {
                        _lockTimedOut = true;
                        return !_isAbandoned;
                    }

                    long poll = ToTimestampTicks(LockPollMilliseconds);
                    int wait = remaining >= poll ? LockPollMilliseconds : (int)(remaining * 1000 / Stopwatch.Frequency) + 1;

                    if (TryWaitForLock(wait))
                    {
                        break;
                    }

                    if (_isAbandoned)
                    {
                        return false;
                    }
                }
            }

            if (_isAbandoned)
            {
                _lock.ReleaseMutex();
                return false;
            }

            _lockTimedOut = false;
            hasLock = true;
            return true;
        }

        private bool TryWaitForLock(int milliseconds)
        {
            try
            {
                return _lock!.WaitOne(milliseconds);
            }
            catch (AbandonedMutexException)
            {
                _isStale = true;
                return true;
            }
        }

        // Returns when a wait for the lock that started at `start` ends: after the lock timeout, and once the sink is
        // stopping, after half the dispose timeout from the first call to Stop, so the writer still has time to write
        // its lines without the lock before the sink stops waiting for it.
        private long FindLockDeadline(long start)
        {
            long deadline = _lockTimeout == Timeout.Infinite ? long.MaxValue : start + ToTimestampTicks(_lockTimeout);
            long stopStarted = Volatile.Read(ref _stopStarted);

            if (stopStarted != 0 && _stopTimeout != Timeout.Infinite)
            {
                deadline = Math.Min(deadline, stopStarted + ToTimestampTicks(_stopTimeout / 2));
            }

            return deadline;
        }

        private static long ToTimestampTicks(int milliseconds)
        {
            return milliseconds * Stopwatch.Frequency / 1000;
        }

        private void ExitLock()
        {
            _lock?.ReleaseMutex();
        }

        // Counts the lines of the file again when the count is stale, then trims the file when it has too many lines.
        private void TrimIfDue()
        {
            if (_isStale)
            {
                _lines = Count();
            }

            if (!_isStale && _lines > maxLines)
            {
                TrimHead();
            }
        }

        // Erases as many multiples of `linesToErase` from the start of the lines as it takes to get to `maxLines` or
        // below, in 1 pass. It moves the lines that stay to the start of the lines and cuts the rest, through the
        // stream the lines are written to, so the file is never opened again. It works in place, so a reader that has
        // the file open without delete sharing can't stop the trim. A failed trim makes the count stale, so the next
        // write counts the lines again.
        private void TrimHead()
        {
            try
            {
                long scanStart = FindScanStart();
                int wanted = LinesToErase(_lines);
                long start = FindLineStart(scanStart, wanted, out int found);

                // The file has fewer lines than counted.
                if (found < wanted)
                {
                    _lines = found;

                    if (found <= maxLines)
                    {
                        return;
                    }

                    wanted = LinesToErase(found);
                    start = FindLineStart(scanStart, wanted, out _);
                }

                _lines = MoveToStart(start, _contentStart);
                _end = _stream.Length;
            }
            catch (Exception e) when (IsWriteFailure(e))
            {
                _isStale = true;
            }
        }

        private int LinesToErase(int lines)
        {
            long excess = (long)lines - maxLines;
            long multiples = (excess + linesToErase - 1) / linesToErase;

            return (int)Math.Min(multiples * linesToErase, lines);
        }

        // Moves the bytes from `from` to the end of the file to `to` and cuts the file after them. Returns the number
        // of line breaks in the bytes it moved, which is the number of lines the file has after the trim.
        private int MoveToStart(long from, long to)
        {
            byte[] buffer = CopyBuffer;
            LineBreakScanner scanner = new(_lineBreak);
            long readPosition = from;
            long writePosition = to;
            int lines = 0;

            while (true)
            {
                _stream.Position = readPosition;
                int read = _stream.Read(buffer, 0, buffer.Length);

                if (read == 0)
                {
                    break;
                }

                if (_lineBreak.Length > 0)
                {
                    lines += scanner.Scan(new ReadOnlySpan<byte>(buffer, 0, read), int.MaxValue, out _);
                }

                _stream.Position = writePosition;
                _stream.Write(buffer, 0, read);

                readPosition += read;
                writePosition += read;
            }

            _stream.SetLength(writePosition);
            return lines;
        }
    }

    /// <summary>
    ///     Provides the encoding of a sink and the bytes it writes for a line break and a preamble.
    /// </summary>
    /// <remarks>
    ///     The sink computes them before it opens the file, so an encoding of the caller's that throws doesn't leave the
    ///     file or the lock open.
    /// </remarks>
    /// <param name="Encoding">The encoding of the file.</param>
    /// <param name="LineBreak">The bytes of <c>"\n"</c>, or no bytes when the encoding throws for it.</param>
    /// <param name="NewLine">The bytes of <see cref="Environment.NewLine"/>, or no bytes when the encoding throws for it.</param>
    /// <param name="Preamble">The preamble of the encoding.</param>
    private readonly record struct EncodedText(
        Encoding Encoding,
        byte[] LineBreak,
        byte[] NewLine,
        byte[] Preamble)
    {
        private static readonly UTF8Encoding _defaultEncoding = new(encoderShouldEmitUTF8Identifier: false);

        public static EncodedText Create(Encoding? encoding)
        {
            encoding ??= _defaultEncoding;

            return new(encoding, GetBytesOrNone(encoding, "\n"), GetBytesOrNone(encoding, Environment.NewLine), encoding.GetPreamble());
        }

        // Returns no bytes when the encoding throws for the text, so the writer treats it like an encoding that writes
        // no bytes for a line break.
        private static byte[] GetBytesOrNone(Encoding encoding, string text)
        {
            try
            {
                return encoding.GetBytes(text);
            }
            catch (EncoderFallbackException)
            {
                return [];
            }
        }
    }

    /// <summary>
    ///     Provides a count of the line breaks in bytes that are read in pieces of any size.
    /// </summary>
    /// <remarks>
    ///     The scanner compares at every multiple of the length of a line break from where the scan started, because in
    ///     UTF-16 and UTF-32 the bytes of a line break also occur across 2 other code units. It keeps a partial match
    ///     from the end of one piece for the next one.
    /// </remarks>
    private struct LineBreakScanner(byte[] lineBreak)
    {
        private bool _isMatch;
        private int _unitOffset;

        // Counts the line breaks in `bytes` until it found `limit` of them. Sets `end` to the index after the last one
        // it counted when it reached `limit`, or to the length of `bytes` when it didn't.
        public int Scan(ReadOnlySpan<byte> bytes, int limit, out int end)
        {
            int found = 0;

            if (lineBreak.Length == 1)
            {
                int next = 0;
                int index;

                while (found < limit && (index = bytes.Slice(next).IndexOf(lineBreak[0])) >= 0)
                {
                    next += index + 1;
                    found++;
                }

                end = found == limit ? next : bytes.Length;
                return found;
            }

            for (int i = 0; i < bytes.Length; i++)
            {
                _isMatch = (_unitOffset == 0 || _isMatch) && bytes[i] == lineBreak[_unitOffset];

                if (++_unitOffset < lineBreak.Length)
                {
                    continue;
                }

                _unitOffset = 0;

                if (_isMatch && ++found == limit)
                {
                    end = i + 1;
                    return found;
                }
            }

            end = bytes.Length;
            return found;
        }
    }
}
