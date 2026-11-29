using AslHelp.Logging;
using System.Collections.ObjectModel;

namespace AslHelp.Tests.Logging;

public partial class LoggerTests
{
    // Adds a sink and writes a line of its own while it writes its first line.
    private sealed class ReentrantSink(
        Logger logger,
        ILogSink added) : ILogSink
    {
        public Collection<string> Messages { get; } = [];

        public LogLevel MinimumLevel => LogLevel.Trace;

        public void Write(in LogEvent logEvent)
        {
            Messages.Add(logEvent.Message);

            if (Messages.Count == 1)
            {
                logger.AddSink(added);
                logger.Log(logEvent with { Message = "inner" });
            }
        }

        public void Dispose() { }
    }
}
