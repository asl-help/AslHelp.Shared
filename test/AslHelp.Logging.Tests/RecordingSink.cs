using System.Collections.ObjectModel;

namespace AslHelp.Logging.Tests;

internal sealed class RecordingSink(
    LogLevel minimumLevel) : ILogSink
{
    public Collection<LogEvent> Events { get; } = [];

    public bool IsDisposed { get; private set; }

    public LogLevel MinimumLevel { get; } = minimumLevel;

    public void Write(in LogEvent logEvent)
    {
        Events.Add(logEvent);
    }

    public void Dispose()
    {
        IsDisposed = true;
    }
}
