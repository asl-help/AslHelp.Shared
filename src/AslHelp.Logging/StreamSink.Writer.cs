using System;
using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace AslHelp.Logging;

public partial class StreamSink
{
    /// <summary>
    ///     Provides the writer thread that formats the queued events and writes them to the stream.
    /// </summary>
    [SuppressMessage(
        "Reliability",
        "CA1001:Types that own disposable fields should be disposable",
        Justification = "The writer thread disposes the stream when it ends, unless the caller keeps it open.")]
    private protected class Writer(
        Stream stream,
        LogLevel minimumLevel,
        StreamSinkOptions options,
        bool leaveOpen)
    {
        // Flushes at 64 KB, so a long burst doesn't keep growing the buffer.
        private const int FlushThreshold = 65536;

        private const int InitialPendingSize = 4096;

        private static readonly byte[] _newLine = Encoding.UTF8.GetBytes(Environment.NewLine);

        private readonly TaskCompletionSource<bool> _completed = new();

        private readonly LogFormatter _formatter = options.Formatter ?? LogFormatter.Create(minimumLevel);

        // Never disposed, because on .NET Framework an add during the disposal can throw an exception that `Enqueue` doesn't catch.
        private readonly BlockingCollection<LogEvent> _queue = options.QueueCapacity is int queueCapacity ? new(queueCapacity) : new();

        // Uses the default format, because the formatter of the caller can be the reason for the drops.
        private readonly LogFormatter _reportFormatter = LogFormatter.Create(minimumLevel);

        private readonly int _stopTimeout = ToMilliseconds(options.DisposeTimeout);

        // Counted since the last report line.
        private int _droppedFormat;
        private int _droppedQueue;
        private int _droppedWrite;

        private volatile bool _isAbandoned;

        private int _isStopping;

        private byte[] _pending = new byte[InitialPendingSize];
        private int _pendingLength;

        // Kept until the report line is written, because a failed write adds the counts back for the next report line.
        private int _reportedFormat;
        private int _reportedQueue;
        private int _reportedWrite;

        // The events in the buffer.
        private int _unflushed;

        protected bool IsAbandoned => _isAbandoned;

        protected Stream Stream { get; } = stream;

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
        ///     Stops taking events and waits up to the dispose timeout for the queued ones to be written.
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
                Open();

                foreach (var logEvent in _queue.GetConsumingEnumerable())
                {
                    if (_isAbandoned)
                    {
                        break;
                    }

                    WriteDroppedCount();
                    Write(logEvent);

                    // Writes the buffer once the queue is empty, so a burst of lines goes out in one write.
                    if (_queue.Count == 0)
                    {
                        Flush();
                    }
                }

                WriteDroppedCount();
                Flush();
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

        /// <summary>
        ///     Runs on the writer thread before the first event is written.
        /// </summary>
        protected virtual void Open() { }

        protected virtual void Append(string line)
        {
            // Only counts the bytes when the line might not fit, because counting takes an extra pass over the line.
            if (Encoding.UTF8.GetMaxByteCount(line.Length) > _pending.Length - _pendingLength - _newLine.Length)
            {
                EnsurePending(Encoding.UTF8.GetByteCount(line) + _newLine.Length);
            }

            _pendingLength += Encoding.UTF8.GetBytes(line, 0, line.Length, _pending, _pendingLength);

            Buffer.BlockCopy(_newLine, 0, _pending, _pendingLength, _newLine.Length);
            _pendingLength += _newLine.Length;

            if (_pendingLength >= FlushThreshold)
            {
                Flush();
            }
        }

        protected void Flush()
        {
            // Doesn't start a write after `Stop` timed out, because `Dispose` has returned and the caller can be using the stream.
            if (_pendingLength == 0 || _isAbandoned)
            {
                return;
            }

            WritePending(_pending, _pendingLength);
        }

        /// <summary>
        ///     Writes the buffer and calls <see cref="ClearPending"/>, or <see cref="DropPending"/> when the write fails.
        /// </summary>
        [SuppressMessage(
            "Design",
            "CA1031:Do not catch general exception types",
            Justification = "The writer thread outlives a stream of the caller's that throws, whatever it throws.")]
        protected virtual void WritePending(byte[] pending, int length)
        {
            try
            {
                Stream.Write(pending, 0, length);

                // Flushes each burst, because a stream with its own buffer wouldn't show the lines until it's closed.
                Stream.Flush();
            }
            catch (Exception)
            {
                DropPending();
                return;
            }

            ClearPending();
        }

        protected void ClearPending()
        {
            _pendingLength = 0;
            _unflushed = 0;
            _reportedQueue = 0;
            _reportedWrite = 0;
            _reportedFormat = 0;

            // Shrinks the buffer to the size of 1 burst, so a large line doesn't keep its memory.
            if (_pending.Length > FlushThreshold * 2)
            {
                _pending = new byte[FlushThreshold];
            }
        }

        /// <summary>
        ///     Clears the buffer and counts its events as dropped by a failed write.
        /// </summary>
        protected void DropPending()
        {
            _ = Interlocked.Add(ref _droppedWrite, _unflushed);
            RestoreCounts();
            ClearPending();
        }

        [SuppressMessage(
            "Design",
            "CA1031:Do not catch general exception types",
            Justification = "The writer thread ends the same way when a stream of the caller's throws, whatever it throws.")]
        protected virtual void Close()
        {
            if (leaveOpen)
            {
                return;
            }

            try
            {
                Stream.Dispose();
            }
            catch (Exception) { }
        }

        // Returns `Timeout.Infinite` past `int.MaxValue` milliseconds, because `Task.Wait` throws for a longer timeout.
        private static int ToMilliseconds(TimeSpan timeout)
        {
            double milliseconds = timeout.TotalMilliseconds;

            return milliseconds > int.MaxValue ? Timeout.Infinite : (int)milliseconds;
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

            Append(_reportFormatter(report));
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
                line = _formatter(in logEvent);

                // Checks for `null`, because a formatter from code without nullable annotations can return it.
                return line is not null;
            }
            catch (Exception)
            {
                line = null;
                return false;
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

        private void RestoreCounts()
        {
            _ = Interlocked.Add(ref _droppedQueue, _reportedQueue);
            _ = Interlocked.Add(ref _droppedWrite, _reportedWrite);
            _ = Interlocked.Add(ref _droppedFormat, _reportedFormat);
        }
    }
}
