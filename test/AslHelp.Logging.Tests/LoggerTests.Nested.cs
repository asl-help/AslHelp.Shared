
namespace AslHelp.Logging.Tests;

public partial class LoggerTests
{
    private sealed class Nested(
        Logger logger)
    {
        public override string ToString()
        {
            logger.Log(LogLevel.Information, $"inner");

            return "nested";
        }
    }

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
