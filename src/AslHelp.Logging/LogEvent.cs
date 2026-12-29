using System;

namespace AslHelp.Logging;

/// <summary>
///     Represents a log line and the place in the source it was written from.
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
    ///     Gets or sets the number of scopes the line was written in. The default is zero.
    /// </summary>
    public int Indent { get; init; }

    /// <summary>
    ///     Gets or sets the UTC time the line was written. The default is the time the event was created.
    /// </summary>
    public DateTime Timestamp { get; init; } = DateTime.UtcNow;
}
