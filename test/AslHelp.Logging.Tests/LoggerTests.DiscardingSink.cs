namespace AslHelp.Logging.Tests;

public partial class LoggerTests
{
    // Doesn't keep any event, so a test only measures what building the line allocates.
    private sealed class DiscardingSink : ILogSink
    {
        public LogLevel MinimumLevel => LogLevel.Trace;

        public void Write(in LogEvent logEvent) { }

        public void Dispose() { }
    }
}
