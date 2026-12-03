using System;
using System.Text;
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
    ///     Once disposal began, the writer waits for the lock of the file for at most half of this time, so it can still
    ///     write its lines without the lock.
    /// </remarks>
    public TimeSpan DisposeTimeout { get; init; } = TimeSpan.FromSeconds(2);

    /// <summary>
    ///     Gets or sets the encoding of the file.
    /// </summary>
    /// <value>
    ///     The encoding of the file, or <see langword="null"/> for UTF-8 without a byte order mark. The default is
    ///     <see langword="null"/>.
    /// </value>
    /// <remarks>
    ///     When the encoding has a preamble, such as a byte order mark, the sink writes it at the start of an empty
    ///     file. A byte order mark at the start of the file stays there when the sink trims the file. A file that has
    ///     content without the preamble doesn't get one. A line the encoding throws for is counted as dropped. An
    ///     encoding that writes no bytes for a line break, or throws for one, leaves no lines to count, so the sink
    ///     doesn't trim the file.
    /// </remarks>
    public Encoding? Encoding { get; init; }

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
    ///     Gets or sets what a write does while the queue is full.
    /// </summary>
    /// <value>
    ///     What a write does while the queue is full. The default is <see cref="FileSinkFullMode.DropNewest"/>.
    /// </value>
    /// <remarks>
    ///     A dropped event is reported in one line with the count once the writer catches up. A waiting write returns
    ///     when the sink is disposed. Its event is dropped. A write on the writer thread of any file sink, such as from
    ///     a formatter, never waits, because the writer it would wait for can be waiting for that thread in turn.
    /// </remarks>
    public FileSinkFullMode FullMode { get; init; }

    /// <summary>
    ///     Gets or sets the time the writer waits for the lock of the file before a write or a trim.
    /// </summary>
    /// <value>
    ///     The time to wait, or <see cref="Timeout.InfiniteTimeSpan"/> to wait until the lock is free. The default is
    ///     5 seconds.
    /// </value>
    /// <remarks>
    ///     Every sink and process that writes the file takes the lock once for each burst of lines with its trim.
    ///     When the wait passes, the writer writes the burst without the lock and skips the trim, so a line of another
    ///     sink can then be torn. Until it gets the lock again, it only checks the lock without waiting. A bounded wait
    ///     keeps a process that has the lock while it's suspended from stopping every other sink of the file. During
    ///     disposal, the wait also ends after half of <see cref="DisposeTimeout"/>.
    /// </remarks>
    public TimeSpan LockTimeout { get; init; } = TimeSpan.FromSeconds(5);

    /// <summary>
    ///     Gets or sets the number of events the queue takes before it's full.
    /// </summary>
    /// <value>
    ///     The number of events the queue takes, or <see langword="null"/> for a queue without a bound. The default
    ///     is 8,192.
    /// </value>
    /// <remarks>
    ///     A bound keeps a stuck disk from taking more and more memory. <see cref="FullMode"/> sets what a write does
    ///     while the queue is full.
    /// </remarks>
    public int? QueueCapacity { get; init; } = 8192;
}
