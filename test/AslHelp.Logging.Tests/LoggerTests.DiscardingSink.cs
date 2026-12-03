namespace AslHelp.Logging.Tests;

public partial class LoggerTests
{
    // Takes every line and keeps none, so a test measures what building the line allocates and nothing else.
    private sealed class DiscardingSink : ILogSink
    {
        public LogLevel MinimumLevel => LogLevel.Trace;

        public void Write(in LogEvent logEvent) { }

        public void Dispose() { }
    }
}
