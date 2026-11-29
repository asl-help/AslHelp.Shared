using AslHelp.Logging;

namespace AslHelp.Tests.Logging;

public partial class LoggerExtensionsTests
{
    // Writes a line of its own each time it's formatted.
    private sealed class Nested(
        Logger logger)
    {
        public override string ToString()
        {
            logger.Log(LogLevel.Information, $"inner");

            return "nested";
        }
    }
}
