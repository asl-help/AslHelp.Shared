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
    ///     The writer opens the file once, when the sink is created, and counts, writes and trims its lines through
    ///     that one stream, so no later open can fail and drop lines. When a write fails, only the lines the
    ///     <see cref="StreamWriter"/> has in its buffer are lost, which the writer counts.
    /// </remarks>
    [SuppressMessage(
        "Reliability",
        "CA1001:Types that own disposable fields should be disposable",
        Justification = "The writer thread disposes the queue, the stream and the stream writer when it ends.")]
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

        // Opened on the thread that creates the sink, so a path that can't be written throws there. It shares reading
        // and writing, so a reader tailing the file can't break the write, and it has no buffer of its own, because
        // the stream writer on top of it buffers the lines.
        private readonly FileStream _stream = new(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.ReadWrite, bufferSize: 1);

        private int _dropped;
        private volatile bool _isAbandoned;
        private int _isStopping;

        // The number of lines in the file, and the number of lines in the buffer of the stream writer.
        // Both are only used on the writer thread.
        private int _lines;
        private int _unflushed;

        private StreamWriter _writer = null!;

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
            try
            {
                _writer = CreateWriter(_stream);
                _lines = CountLines();

                foreach (var logEvent in _queue.GetConsumingEnumerable())
                {
                    if (_isAbandoned)
                    {
                        break;
                    }

                    WriteDroppedCount();
                    Write(logEvent);

                    // Flushes once the queue is empty, so a burst of lines reaches the disk in one write.
                    if (_queue.Count == 0)
                    {
                        _ = Flush();
                    }
                }

                WriteDroppedCount();
            }
            finally
            {
                Close();

                // Stops taking events if the loop ever ends early, so an event queued after it is dropped, not kept.
                if (Interlocked.Exchange(ref _isStopping, 1) == 0)
                {
                    _queue.CompleteAdding();
                }

                _queue.Dispose();
                _ = _completed.TrySetResult(true);
            }
        }

        // Keeps the stream open when the stream writer is replaced after a failed write.
        private static StreamWriter CreateWriter(FileStream stream)
        {
            return new(stream, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false), bufferSize: 4096, leaveOpen: true);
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
            try
            {
                _ = FindLineStart(_stream, new byte[CopyBufferSize], int.MaxValue, out int lines);
                return lines;
            }
            catch (Exception e) when (IsWriteFailure(e))
            {
                return 0;
            }
            finally
            {
                MoveToEnd();
            }
        }

        // Writes one line with the number of events dropped since the last such line, by the full queue or by a write
        // that failed.
        private void WriteDroppedCount()
        {
            int dropped = Interlocked.Exchange(ref _dropped, 0);

            if (dropped > 0)
            {
                Write(new LogEvent(LogLevel.Warning, SR.FormatLogLinesDropped(dropped), "", "", 0));
            }
        }

        // Formats the event with the default formatter when the formatter throws, so the line isn't lost. A write
        // that fails drops the lines that haven't reached the file and counts them, so one failure never stops the
        // writer and no line is lost without a trace.
        private void Write(in LogEvent logEvent)
        {
            if (!TryFormat(formatter, logEvent, out string? line) && !TryFormat(defaultFormatter, logEvent, out line))
            {
                return;
            }

            try
            {
                _writer.WriteLine(line);
                _unflushed++;
                _lines++;

                if (_lines > maxLines && Flush())
                {
                    _lines = TrimHead(_lines);
                }
            }
            catch (Exception e) when (IsWriteFailure(e))
            {
                DropUnflushed();
            }
        }

        // Returns false when the write fails, after the lines that didn't reach the file are counted.
        private bool Flush()
        {
            try
            {
                _writer.Flush();
                _unflushed = 0;

                return true;
            }
            catch (Exception e) when (IsWriteFailure(e))
            {
                DropUnflushed();
                return false;
            }
        }

        // Counts the lines in the buffer of the stream writer as dropped, so the next line reports them. Then it starts
        // over with a new stream writer at the end of the file.
        private void DropUnflushed()
        {
            _ = Interlocked.Add(ref _dropped, _unflushed);
            _lines -= _unflushed;
            _unflushed = 0;

            try
            {
                _writer.Dispose();
            }
            catch (Exception e) when (IsWriteFailure(e)) { }

            _writer = CreateWriter(_stream);
            MoveToEnd();
        }

        private void MoveToEnd()
        {
            try
            {
                _ = _stream.Seek(0, SeekOrigin.End);
            }
            catch (Exception e) when (IsWriteFailure(e)) { }
        }

        private void Close()
        {
            _ = Flush();

            try
            {
                _writer.Dispose();
            }
            catch (Exception e) when (IsWriteFailure(e)) { }

            try
            {
                _stream.Dispose();
            }
            catch (Exception e) when (IsWriteFailure(e)) { }
        }

        // Moves the lines after the first `linesToErase` to the start of the file and cuts the rest, through the
        // stream the lines are written to, so the file is never opened again. It works in place, so a reader that has
        // the file open without delete sharing can't stop the trim. When the trim fails, the log grows by
        // `linesToErase` more lines before the next try.
        private int TrimHead(int lines)
        {
            try
            {
                byte[] buffer = new byte[CopyBufferSize];

                long start = FindLineStart(_stream, buffer, linesToErase, out int erased);
                MoveToStart(_stream, buffer, start);

                return Math.Max(lines - erased, 0);
            }
            catch (Exception e) when (IsWriteFailure(e))
            {
                return lines - linesToErase;
            }
            finally
            {
                MoveToEnd();
            }
        }
    }
}
