# AslHelp.Shared

[![AslHelp.Shared on NuGet](https://img.shields.io/nuget/vpre/AslHelp.Shared?label=AslHelp.Shared)](https://www.nuget.org/packages/AslHelp.Shared)

AslHelp.Shared is a small .NET library with the pieces the other AslHelp packages share. It has `Result` types for operations that fail without throwing, a `Logger` with sinks and options that bind from JSONC with checks and a schema.

## Install

```
dotnet add package AslHelp.Shared
```

## Usage

### Returning a result

A method returns a `Result<T>` with either a value or a `ResultError`. Each kind of failure is a sealed error record with a factory method for each case:

```cs
public sealed record LevelError : ResultError
{
    private LevelError(string message)
    {
        Message = message;
    }

    public override string Message { get; }

    public static LevelError Negative(int level)
    {
        return new($"Level {level} is negative.");
    }
}

Result<int> ReadLevel(int raw)
{
    if (raw < 0)
    {
        return LevelError.Negative(raw);
    }

    return raw;
}
```

`Result` works the same way for operations that don't return a value.

### Reading a result

`TryUnwrap` reads a result and hands the error back up when it failed:

```cs
Result<string> DescribeLevel(int raw)
{
    if (!ReadLevel(raw).TryUnwrap(out var level, out var error))
    {
        return error;
    }

    return $"Level {level}";
}
```

`Unwrap` returns the value and throws an `InvalidOperationException` with the error's message when the result failed. `Expect` throws with a message you pass, followed by the error's message. `UnwrapOr` returns a fallback in that case instead of throwing.

### Chaining

`AndThen` and `Map` run the next step only after a success. `Match` turns the outcome into one value:

```cs
string DescribeNextLevel(int raw)
{
    return ReadLevel(raw)
        .AndThen(level => ReadLevel(level + 1))
        .Map(level => level * 2)
        .Match(level => $"Level {level}", error => error.Message);
}
```

`OrElse` recovers from a failure, `MapErr` replaces the error and `Inspect` looks at the value without changing the result.

### Exceptions

`ExceptionError` turns a caught exception into a failure with the exception's message:

```cs
try
{
    return File.ReadAllText(path);
}
catch (IOException ex)
{
    return ExceptionError.FromException(ex);
}
```

### Logging

A `Logger` writes each line to every sink that accepts its level. `FileSink` writes to a file on its own thread and trims the file when it grows past `maxLines`, so a long run never fills the disk:

```cs
using var logger = new Logger();
logger.AddSink(new FileSink("logs/run.log", LogLevel.Debug, maxLines: 10_000, linesToErase: 1_000));

logger.Log(LogLevel.Information, $"Found level {level}.");

using (logger.BeginScope(LogLevel.Debug, "Reading the player"))
{
    logger.Log(LogLevel.Debug, $"Health is {health}.");
}
```

`BeginScope` writes its header and indents every line of the same async flow by two more spaces, marked with `=>`, until it is disposed.

`Log` only builds an interpolated message when a sink writes at its level, so a trace line in a hot loop costs nothing while trace is off. `Log` and `BeginScope` are members of `Logger`, so a script that calls them through `dynamic` finds them too. A call through `dynamic` doesn't record the member, file and line it was written in. `FileSink` formats the lines on its own thread too. When the disk falls behind by more than 8,192 lines, it drops new lines and writes how many once it catches up. `linesToErase` must be at least a sixteenth of `maxLines`.

A line looks like `[2026-10-28 12:00:00.000] [info] Found level 3.`. At `LogLevel.Trace` it also says where it was written. Your own sink implements `ILogSink`, and `LogFormatter.Create` gives it the same lines.

### Options

An options type is a class marked `[Options]`. `OptionsBinder.Deserialize` binds a JSON document to it with camel case keys and refuses a key no member takes, so a typo fails instead of binding to nothing. An enum reads the kebab case name of each member, and an `int` reads a JSON number or a `"0x"` hex string:

```cs
[Options]
public sealed class Settings
{
    public LogLevel? Level { get; set; }

    public required int Size { get; set; }

    public Output Output { get; set; } = new();

    public List<Target> Targets { get; set; } = [];
}

[Options]
public sealed class Output
{
    public OutputKind Kind { get; set; }

    [RequiredWhen("output.kind", "file")]
    public string? Path { get; set; }
}

[Options]
[RequiredAnyOf("hash", "size")]
public sealed class Target
{
    [Pattern("^[0-9a-fA-F]{64}$")]
    public string? Hash { get; set; }

    public int? Size { get; set; }
}
```

```jsonc
{
  "level": "info",
  "size": "0x40",
  "output": { "kind": "file", "path": "logs/run.log" },
  "targets": [{ "size": 4096 }],
}
```

```cs
using var document = JsonDocument.Parse(jsonc, new() { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
var settings = OptionsBinder.Deserialize<Settings>(document.RootElement, "$schema")!;

OptionsValidator.ThrowIfMissingRequired(settings, "settings.jsonc");
OptionsValidator.ValidateValues(settings, "settings.jsonc");
```

`ThrowIfMissingRequired` checks every `required` member, every `[RequiredWhen]` whose deciding option has one of the listed values and every `[RequiredAnyOf]`. `ValidateValues` checks every `[Pattern]` and every rule of your own that derives from `OptionValidationAttribute`. Both reach into sections and into the items of lists and dictionaries, nested ones too, and an error names the file and the path, such as `targets[0].hash`. A `[Pattern]` matches the way the JSON schema does, so `$` only matches at the end of the value.

`Choice.TryParse` reads an enum from text that doesn't come from a document. `[ChoiceAlias]` gives an enum member another spelling, such as `info` for `LogLevel.Information`. `ColonKeys.Expand(node, typeof(Settings))` turns an `"output:kind"` key into the nested form before binding. It works in every object of an `[Options]` type and leaves the keys of a dictionary whole, so a key such as `C:\Games` stays one key.

### Schema export

`OptionsSchemaExporter.Export` writes the JSON schema of an options type from the same contract the binder uses, so the schema and the binder never disagree about which keys exist:

```cs
var schema = OptionsSchemaExporter.Export(typeof(Settings), "Widget settings", allowColonKeys: true);

File.WriteAllText("settings.schema.json", schema.ToJsonString());
```

The schema states the rules the validator checks: the spellings of each enum, both spellings of an `int`, the required options and the rules of the marks. A `[Description]` on a member becomes its `description`. A document points its editor at the file with `"$schema"`.

## Contributing

You need the .NET SDK version from `global.json`. These are the commands CI runs:

```
dotnet build
dotnet test
dotnet format --severity info --verify-no-changes
```

The `net4.8.1` tests only run on Windows.

## License

[0BSD](license.md)
