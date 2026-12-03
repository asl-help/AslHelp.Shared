using AslHelp.Options;
using System.ComponentModel;

internal sealed class Settings
{
    [Description("The lowest level to log.")]
    public Level? Level { get; set; }

    [Description("The buffer size in bytes.")]
    public required int Size { get; set; }

    [Description("Where the log goes.")]
    public Output Output { get; set; } = new();
}

internal sealed class Output
{
    [Description("The kind of output.")]
    public OutputKind Kind { get; set; } = OutputKind.Console;

    [Description("The file to write to.")]
    [RequiredWhen(nameof(Kind), OutputKind.File)]
    public string? Path { get; set; }
}

internal enum OutputKind
{
    Console,
    File,
}

// Gives each level the four-letter alias a log line shows.
internal enum Level
{
    [ChoiceAlias("trce")]
    Trace,

    [ChoiceAlias("dbug")]
    Debug,

    [ChoiceAlias("info")]
    Information,

    [ChoiceAlias("warn")]
    Warning,

    [ChoiceAlias("fail")]
    Error,

    Off,
}
