using AslHelp.Logging;
using System.Collections.Generic;

namespace AslHelp.Tests.Logging;

public partial class LoggerTests
{
    private sealed class ChangingLevelSink(LogLevel level) : ILogSink
    {
        public LogLevel Level { get; set; } = level;

        public List<string> Messages { get; } = [];

        public LogLevel MinimumLevel => Level;

        public void Write(in LogEvent logEvent)
        {
            Messages.Add(logEvent.Message);
        }

        public void Dispose() { }
    }
}
