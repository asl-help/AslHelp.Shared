using System;
using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Security;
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
        Justification = "The writer thread disposes the queue when it ends.")]
    private sealed class Writer(
        string path,
        int maxLines,
        int linesToErase,
        LogFormatter formatter,
        LogFormatter defaultFormatter)
    {
        // The number of events the queue takes before it drops new ones, which bounds the memory a stuck disk takes.
        private const int Capacity = 8192;

        private const int CopyBufferSize = 81920;

        private static readonly TimeSpan _stopTimeout = TimeSpan.FromSeconds(2);

        private readonly TaskCompletionSource<bool> _completed = new();
        private readonly BlockingCollection<LogEvent> _queue = [with(Capacity)];

        private int _dropped;
        private volatile bool _isAbandoned;
        private int _isStopping;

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
                    _ = Interlocked.Increment(ref _dropped);
                }
            }
            // The writer can stop and dispose the queue between the check and the add, which drops the event.
            catch (InvalidOperationException) { }
        }

        /// <summary>
        ///     Stops taking events and waits up to two seconds for the queued ones to reach the file.
        /// </summary>
        /// <remarks>
        ///     The wait is bounded, so a stuck disk never blocks disposal. After the wait, the writer drops what it
        ///     hasn't written yet and closes the file, so a new sink for the same file doesn't share it for long.
        /// </remarks>
        public void Stop()
        {
            if (Interlocked.Exchange(ref _isStopping, 1) != 0)
            {
                return;
            }

            _queue.CompleteAdding();

            if (!_completed.Task.Wait(_stopTimeout))
            {
                _isAbandoned = true;
            }
        }

        public void Run()
        {
            StreamWriter? writer = null;

            try
            {
                int lines = CountLines();

                // Opens the file before the first event, so a sink that never gets a line still leaves its file behind.
                TryOpen(ref writer);

                foreach (var logEvent in _queue.GetConsumingEnumerable())
                {
                    if (_isAbandoned)
                    {
                        break;
                    }

                    WriteDroppedCount(ref writer, ref lines);
                    Write(ref writer, ref lines, logEvent);

                    // Flushes once the queue is empty, so a burst of lines reaches the disk in one write.
                    if (_queue.Count == 0)
                    {
                        Flush(ref writer);
                    }
                }

                WriteDroppedCount(ref writer, ref lines);
            }
            finally
            {
                Close(ref writer);

                // Stops taking events if the loop ever ends early, so an event queued after it is dropped, not kept.
                if (Interlocked.Exchange(ref _isStopping, 1) == 0)
                {
                    _queue.CompleteAdding();
                }

                _queue.Dispose();
                _ = _completed.TrySetResult(true);
            }
        }

        private static void Close(ref StreamWriter? writer)
        {
            try
            {
                writer?.Dispose();
            }
            catch (Exception e) when (IsWriteFailure(e)) { }

            writer = null;
        }

        private static void Flush(ref StreamWriter? writer)
        {
            try
            {
                writer?.Flush();
            }
            catch (Exception e) when (IsWriteFailure(e))
            {
                Close(ref writer);
            }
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

        // Finds where the line after the first `count` lines starts, or the end of the file when it has fewer lines.
        private static long FindLineStart(FileStream stream, byte[] buffer, int count, out int found)
        {
            long position = 0;
            int read;

            found = 0;
            stream.Position = 0;

            while ((read = stream.Read(buffer, 0, buffer.Length)) > 0)
            {
                for (int i = 0; i < read; i++)
                {
                    if (buffer[i] == '\n' && ++found == count)
                    {
                        return position + i + 1;
                    }
                }

                position += read;
            }

            return position;
        }

        private static void MoveToStart(FileStream stream, byte[] buffer, long start)
        {
            long readPosition = start;
            long writePosition = 0;

            while (true)
            {
                stream.Position = readPosition;
                int read = stream.Read(buffer, 0, buffer.Length);

                if (read == 0)
                {
                    break;
                }

                stream.Position = writePosition;
                stream.Write(buffer, 0, read);

                readPosition += read;
                writePosition += read;
            }

            stream.SetLength(writePosition);
        }

        // Counts the lines already in the file and returns 0 when the file can't be read, because a late first trim
        // beats a writer that never starts.
        private int CountLines()
        {
            if (!File.Exists(path))
            {
                return 0;
            }

            int lines = 0;

            try
            {
                using StreamReader reader = new(new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite));

                while (reader.ReadLine() is not null)
                {
                    lines++;
                }
            }
            catch (Exception e) when (IsWriteFailure(e))
            {
                return 0;
            }

            return lines;
        }

        private void TryOpen(ref StreamWriter? writer)
        {
            try
            {
                writer = Open();
            }
            catch (Exception e) when (IsWriteFailure(e)) { }
        }

        // Opens with `FileShare.ReadWrite`, so a reader tailing the file can't break the write.
        private StreamWriter Open()
        {
            FileStream stream = new(path, FileMode.Append, FileAccess.Write, FileShare.ReadWrite);

            return new(stream);
        }

        // Writes one line with the number of events the full queue dropped since the last such line.
        private void WriteDroppedCount(ref StreamWriter? writer, ref int lines)
        {
            int dropped = Interlocked.Exchange(ref _dropped, 0);

            if (dropped > 0)
            {
                Write(ref writer, ref lines, new LogEvent(LogLevel.Warning, SR.FormatLogLinesDropped(dropped), "", "", 0));
            }
        }

        // Formats the event with the default formatter when the formatter throws, so the line isn't lost. Drops the
        // event when the file fails, and opens the file again for the next event, so one failure never stops the writer.
        private void Write(ref StreamWriter? writer, ref int lines, in LogEvent logEvent)
        {
            if (!TryFormat(formatter, logEvent, out string? line) && !TryFormat(defaultFormatter, logEvent, out line))
            {
                return;
            }

            try
            {
                writer ??= Open();
                writer.WriteLine(line);
                lines++;

                if (lines > maxLines)
                {
                    Close(ref writer);
                    lines = TrimHead(lines);
                }
            }
            catch (Exception e) when (IsWriteFailure(e))
            {
                Close(ref writer);
            }
        }

        // Moves the lines after the first `linesToErase` to the start of the file and cuts the rest. It works in
        // place, so a reader that holds the file without delete sharing can't stop the trim. When the file can't be
        // opened, the log grows by `linesToErase` more lines before the next try.
        private int TrimHead(int lines)
        {
            try
            {
                using FileStream stream = new(path, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite | FileShare.Delete);
                byte[] buffer = new byte[CopyBufferSize];

                long start = FindLineStart(stream, buffer, linesToErase, out int erased);
                MoveToStart(stream, buffer, start);

                return Math.Max(lines - erased, 0);
            }
            catch (Exception e) when (IsWriteFailure(e))
            {
                return lines - linesToErase;
            }
        }
    }
}
