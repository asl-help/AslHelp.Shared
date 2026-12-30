using System;

namespace AslHelp.Logging;

/// <summary>
///     Defines a destination for log lines.
/// </summary>
public interface ILogSink : IDisposable
{
    /// <summary>
    ///     Gets the lowest level the sink writes. Must not change once the sink is added to a <see cref="Logger"/>.
    /// </summary>
    LogLevel MinimumLevel { get; }

    /// <summary>
    ///     Writes a line.
    /// </summary>
    /// <param name="logEvent">The line to write.</param>
    /// <remarks>
    ///     A <see cref="Logger"/> only passes lines at <see cref="MinimumLevel"/> or above.
    ///     Must not throw, because an exception keeps the line from the sinks that were added later.
    ///     Must ignore a line that arrives after the sink was disposed.
    /// </remarks>
    void Write(in LogEvent logEvent);
}
