using System;

namespace AslHelp.Logging;

/// <summary>
///     Specifies the parts of a line that a formatter from <c>LogFormatter.Create</c> writes besides the message.
/// </summary>
/// <remarks>
///     The message and the indent of a line in a scope are always written. The chosen parts are written in the order
///     <c>[timestamp] [level] indent message (location)</c>.
/// </remarks>
[Flags]
public enum LogParts
{
    /// <summary>
    ///     Only the indent and the message.
    /// </summary>
    None = 0,

    /// <summary>
    ///     The time the line was written, in local time, as <c>[yyyy-MM-dd HH:mm:ss.fff]</c>.
    /// </summary>
    Timestamp = 1,

    /// <summary>
    ///     The short name of the level, such as <c>[info]</c>.
    /// </summary>
    Level = 2,

    /// <summary>
    ///     The place the line was written from, as <c>(member @ File.cs:line)</c> after the message.
    /// </summary>
    Location = 4,
}
