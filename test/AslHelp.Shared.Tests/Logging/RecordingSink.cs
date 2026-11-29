using AslHelp.Logging;
using System.Collections.ObjectModel;

namespace AslHelp.Tests.Logging;

/// <summary>
///     Represents a sink that keeps every event it receives, so a test can assert on the level gate.
/// </summary>
internal sealed class RecordingSink(
    LogLevel minimumLevel) : ILogSink
{
    /// <summary>
    ///     Gets every event this sink received, in order.
    /// </summary>
    public Collection<LogEvent> Events { get; } = [];

    /// <summary>
    ///     Gets a value indicating whether the logger disposed this sink.
    /// </summary>
    public bool IsDisposed { get; private set; }

    /// <inheritdoc/>
    public LogLevel MinimumLevel { get; } = minimumLevel;

    /// <inheritdoc/>
    public void Write(in LogEvent logEvent)
    {
        Events.Add(logEvent);
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        IsDisposed = true;
    }
}
