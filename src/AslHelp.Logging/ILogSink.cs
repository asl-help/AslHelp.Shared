using System;

namespace AslHelp.Logging;

/// <summary>
///     Defines a destination for log lines.
/// </summary>
public interface ILogSink : IDisposable
{
    /// <summary>
    ///     Gets the lowest level the sink writes.
    /// </summary>
    /// <remarks>
    ///     A <see cref="Logger"/> reads it when the sink is added, so it must not change afterward. Lines below it never
    ///     reach <see cref="Write"/>.
    /// </remarks>
    LogLevel MinimumLevel { get; }

    /// <summary>
    ///     Writes a line.
    /// </summary>
    /// <param name="logEvent">The line to write.</param>
    /// <remarks>
    ///     An implementation must not throw, because the <see cref="Logger"/> calls every sink in turn and a throw skips
    ///     the rest. A line written while the logger is disposed can reach the sink after it was disposed, and an
    ///     implementation drops that line.
    /// </remarks>
    void Write(in LogEvent logEvent);
}
