using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace AslHelp.Logging;

/// <summary>
///     Represents a sink that writes UTF-8 log lines to a stream on its own thread.
/// </summary>
public partial class StreamSink
    : ILogSink
{
    private readonly Writer _writer;

    /// <summary>
    ///     Initializes a new instance of the <see cref="StreamSink"/> class.
    /// </summary>
    /// <param name="stream">The stream to write to.</param>
    /// <param name="minimumLevel">The lowest level to write.</param>
    /// <param name="options">The other settings of the sink, or <see langword="null"/> for the defaults.</param>
    /// <param name="leaveOpen">
    ///     <see langword="true"/> to leave the stream open after the sink is disposed, or <see langword="false"/> to close
    ///     it.
    /// </param>
    /// <exception cref="ArgumentException">
    ///     <paramref name="stream"/> doesn't support writing.
    /// </exception>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="stream"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">
    ///     <see cref="StreamSinkOptions.QueueCapacity"/> is less than one.
    ///     <para>-or-</para>
    ///     <see cref="StreamSinkOptions.DisposeTimeout"/> is negative and isn't <see cref="Timeout.InfiniteTimeSpan"/>.
    /// </exception>
    /// <remarks>
    ///     Don't use the stream before the sink is disposed, unless the stream is thread-safe.
    /// </remarks>
    public StreamSink(Stream stream, LogLevel minimumLevel, StreamSinkOptions? options = null, bool leaveOpen = false)
        : this(minimumLevel, CreateWriter(stream, minimumLevel, options, leaveOpen)) { }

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
    ///     Stops the writer and closes the stream, unless the sink leaves it open.
    /// </summary>
    /// <remarks>
    ///     Every call waits up to <see cref="StreamSinkOptions.DisposeTimeout"/> for the queued lines to be written, even a
    ///     second call.
    ///     After a timeout, a write that already started can still use a stream the sink leaves open.
    ///     A call from the formatter always waits for the whole timeout, because it blocks the writer thread.
    /// </remarks>
    public void Dispose()
    {
        Dispose(true);
        GC.SuppressFinalize(this);
    }

    /// <summary>
    ///     Stops the writer when <paramref name="disposing"/> is <see langword="true"/>, which also closes the stream unless
    ///     the sink leaves it open.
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

    private static Writer CreateWriter(Stream stream, LogLevel minimumLevel, StreamSinkOptions? options, bool leaveOpen)
    {
        ArgumentNullException.ThrowIfNull(stream);

        if (!stream.CanWrite)
        {
            ThrowHelper.ThrowStreamNotWritable(nameof(stream));
        }

        options ??= new();

        ValidateOptions(options);

        return new(stream, minimumLevel, options, leaveOpen);
    }
}
