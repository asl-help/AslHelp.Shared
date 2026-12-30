using System;
using System.Threading;

namespace AslHelp.Logging;

/// <summary>
///     Provides the settings of a <see cref="FileSink"/> that most sinks leave at their defaults.
/// </summary>
/// <remarks>
///     The <see cref="FileSink"/> constructor checks the values, so an instance can be built in any order and reused.
/// </remarks>
public sealed class FileSinkOptions
{
    /// <summary>
    ///     Gets or sets the time <see cref="FileSink.Dispose"/> waits for the queued lines to reach the file.
    /// </summary>
    /// <value>
    ///     The time to wait, or <see cref="Timeout.InfiniteTimeSpan"/> to wait until every queued line is written. The
    ///     default is 2 seconds.
    /// </value>
    /// <remarks>
    ///     Every call to <see cref="FileSink.Dispose"/> waits, a second call too. The lines still queued after the wait
    ///     are dropped, and the writer writes nothing more. A bounded wait keeps a stuck disk from blocking disposal.
    /// </remarks>
    public TimeSpan DisposeTimeout { get; init; } = TimeSpan.FromSeconds(2);

    /// <summary>
    ///     Gets or sets the formatter for each line.
    /// </summary>
    /// <value>
    ///     The formatter for each line, or <see langword="null"/> for the one <c>LogFormatter.Create</c> returns for
    ///     the minimum level of the sink. The default is <see langword="null"/>.
    /// </value>
    /// <remarks>
    ///     The formatter runs on the writer thread. A line it throws for is written in the format of the default
    ///     formatter instead. When the default formatter throws for the line too, the line is counted as dropped.
    /// </remarks>
    public LogFormatter? Formatter { get; init; }

    /// <summary>
    ///     Gets or sets the number of events the queue takes before it's full.
    /// </summary>
    /// <value>
    ///     The number of events the queue takes, or <see langword="null"/> for a queue without a bound. The default
    ///     is 8,192.
    /// </value>
    /// <remarks>
    ///     A bound keeps a stuck disk from taking more and more memory. A new event is dropped and counted while the
    ///     queue is full.
    /// </remarks>
    public int? QueueCapacity { get; init; } = 8192;
}
