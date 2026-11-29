using AslHelp.Logging;
using System;

namespace AslHelp.Tests.Logging;

public partial class LoggerTests
{
    private sealed class ThrowingSink : ILogSink
    {
        public LogLevel MinimumLevel => LogLevel.Trace;

        public void Write(in LogEvent logEvent) { }

        public void Dispose()
        {
            throw new InvalidOperationException("The sink can't close.");
        }
    }
}
