namespace AslHelp.Tests.Logging;

public partial class LoggerTests
{
    private sealed class Counted
    {
        public int Renders { get; private set; }

        public override string ToString()
        {
            Renders++;

            return "counted";
        }
    }
}
