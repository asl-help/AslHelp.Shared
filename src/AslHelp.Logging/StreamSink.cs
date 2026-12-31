using System;
using System.Threading;
using System.Threading.Tasks;

namespace AslHelp.Logging;

/// <summary>
///     Represents a sink that writes log lines to a stream on its own thread.
/// </summary>
public partial class StreamSink
    : ILogSink
{
    private readonly Writer _writer;

    private protected StreamSink(LogLevel minimumLevel, Writer writer)
    {
        MinimumLevel = minimumLevel;

        _writer = writer;

        _ = Task.Factory.StartNew(
            _writer.Run,
            CancellationToken.None,
            TaskCreationOptions.LongRunning,
            TaskScheduler.Default);
    }

    /// <inheritdoc/>
    public LogLevel MinimumLevel { get; }

    /// <inheritdoc/>
    /// <remarks>
    ///     An event is dropped while the queue is full, when <see cref="StreamSinkOptions.Formatter"/> throws or returns
    ///     <see langword="null"/>, or when the write fails. The sink counts these events and writes 1 line with the counts
    ///     in the default format once it can write again.
    ///     An event written after <see cref="Dispose()"/> is dropped without being counted.
    /// </remarks>
    public void Write(in LogEvent logEvent)
    {
        _writer.Enqueue(logEvent);
    }

    /// <summary>
    ///     Stops the writer and closes the stream.
    /// </summary>
    /// <remarks>
    ///     Every call waits up to <see cref="StreamSinkOptions.DisposeTimeout"/> for the queued lines to be written, even a
    ///     second call.
    ///     A call from the formatter always waits for the whole timeout, because it blocks the writer thread.
    /// </remarks>
    public void Dispose()
    {
        Dispose(true);
        GC.SuppressFinalize(this);
    }

    /// <summary>
    ///     Stops the writer and closes the stream when <paramref name="disposing"/> is <see langword="true"/>.
    /// </summary>
    /// <param name="disposing">
    ///     <see langword="true"/> for a call from <see cref="Dispose()"/>, or <see langword="false"/> for a call from a
    ///     finalizer.
    /// </param>
    protected virtual void Dispose(bool disposing)
    {
        if (disposing)
        {
            _writer.Stop();
        }
    }

    private protected static void ValidateOptions(StreamSinkOptions options)
    {
        if (options.QueueCapacity is int queueCapacity)
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(queueCapacity, 1, $"{nameof(options)}.{nameof(StreamSinkOptions.QueueCapacity)}");
        }

        if (options.DisposeTimeout < TimeSpan.Zero && options.DisposeTimeout != Timeout.InfiniteTimeSpan)
        {
            ThrowHelper.ThrowTimeoutNegative(options.DisposeTimeout, $"{nameof(options)}.{nameof(StreamSinkOptions.DisposeTimeout)}");
        }
    }
}
