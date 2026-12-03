
namespace AslHelp.Logging.Tests;

public partial class LoggerTests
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

    // Writes a debug line of its own each time it's formatted.
    private sealed class NestedAtDebug(
        Logger logger)
    {
        public override string ToString()
        {
            logger.LogDebug($"inner {1}");

            return "nested";
        }
    }
}
