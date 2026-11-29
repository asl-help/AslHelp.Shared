namespace AslHelp.Results.Tests;

internal sealed record TestError : ResultError
{
    private TestError(string message)
    {
        Message = message;
    }

    public override string Message { get; }

    public static TestError Failed(string message)
    {
        return new(message);
    }
}
