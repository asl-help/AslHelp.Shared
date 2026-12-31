using System;
using System.Threading;

namespace AslHelp.Logging;

/// <summary>
///     Provides the optional settings of a <see cref="StreamSink"/>.
/// </summary>
public sealed class StreamSinkOptions
{
    /// <summary>
    ///     Gets or sets the time <see cref="StreamSink.Dispose()"/> waits for the queued lines to be written. The default
    ///     is 2 seconds.
    /// </summary>
    /// <remarks>
    ///     The lines that are still queued after the wait are dropped.
    ///     Use <see cref="Timeout.InfiniteTimeSpan"/> to wait for every line.
    /// </remarks>
    public TimeSpan DisposeTimeout { get; init; } = TimeSpan.FromSeconds(2);

    /// <summary>
    ///     Gets or sets the formatter for each line, or <see langword="null"/> for the one <c>LogFormatter.Create</c>
    ///     returns for the minimum level of the sink. The default is <see langword="null"/>.
    /// </summary>
    /// <remarks>
    ///     The formatter runs on the writer thread of the sink.
    /// </remarks>
    public LogFormatter? Formatter { get; init; }

    /// <summary>
    ///     Gets or sets the number of events the queue takes before it drops new ones, or <see langword="null"/> for no
    ///     limit. The default is 8,192.
    /// </summary>
    public int? QueueCapacity { get; init; } = 8192;
}
