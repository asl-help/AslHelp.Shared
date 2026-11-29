using AslHelp.Logging;
using AslHelp.Options;
using System.ComponentModel;

[Options]
internal sealed class Settings
{
    [Description("The lowest level to log.")]
    public LogLevel? Level { get; set; }

    [Description("The buffer size in bytes.")]
    public required int Size { get; set; }

    [Description("Where the log goes.")]
    public Output Output { get; set; } = new();
}

[Options]
internal sealed class Output
{
    [Description("The kind of output.")]
    public OutputKind Kind { get; set; } = OutputKind.Console;

    [Description("The file to write to.")]
    [RequiredWhen("output.kind", "file")]
    public string? Path { get; set; }
}

internal enum OutputKind
{
    Console,
    File,
}
