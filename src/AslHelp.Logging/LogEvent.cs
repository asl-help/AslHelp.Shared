using System;

namespace AslHelp.Logging;

/// <summary>
///     Represents one log line and the place in the source it was written from.
/// </summary>
/// <param name="Level">The level the line was written at.</param>
/// <param name="Message">The text of the line.</param>
/// <param name="MemberName">The member the line was written from.</param>
/// <param name="FilePath">The source file the line was written from.</param>
/// <param name="LineNumber">The source line the line was written from, or zero when it isn't known.</param>
public readonly record struct LogEvent(
    LogLevel Level,
    string Message,
    string MemberName,
    string FilePath,
    int LineNumber)
{
    /// <summary>
    ///     Gets or sets the number of scopes the line was written in.
    /// </summary>
    /// <value>
    ///     The number of scopes the line was written in. The default is zero.
    /// </value>
    /// <remarks>
    ///     <see cref="Logger.Log(in LogEvent)"/> adds the number of scopes open on the logger, so a sink that formats
    ///     the line later still indents it by the depth it was written at.
    /// </remarks>
    public int Indent { get; init; }

    /// <summary>
    ///     Gets or sets the time the line was written, in UTC.
    /// </summary>
    /// <value>
    ///     The time the line was written. The default is the time the event was created.
    /// </value>
    /// <remarks>
    ///     A sink that writes on a thread of its own formats the line later, so the event has the time and the
    ///     formatter doesn't read the clock.
    /// </remarks>
    public DateTime Timestamp { get; init; } = DateTime.UtcNow;
}
