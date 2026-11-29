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

`Log` only builds an interpolated message when a sink writes at its level, so a trace line in a hot loop costs nothing while trace is off. `FileSink` formats the lines on its own thread too. When the disk falls behind by more than 8,192 lines, it drops new lines and writes how many once it catches up. `linesToErase` must be at least a sixteenth of `maxLines`.

A line looks like `[2026-10-28 12:00:00.000] [info] Found level 3.`. At `LogLevel.Trace` it also says where it was written. Your own sink implements `ILogSink`, and `LogFormatter.Create` gives it the same lines.

### Options

An options type is a class marked `[Options]`. `OptionsBinder.Deserialize` binds a JSONC document to it with camel case keys and refuses a key no member takes, so a typo fails instead of binding to nothing. A whole number reads as a JSON number or a `"0x"` hex string:

```cs
[Options]
public sealed class Settings
{
    [Choice(typeof(LogLevel))]
    public string? Level { get; set; }

    public required int Size { get; set; }

    public Output Output { get; set; } = new();
}

[Options]
public sealed class Output
{
    [Choice(typeof(OutputKind))]
    public string Kind { get; set; } = "console";

    [RequiredWhen("output.kind", "file")]
    public string? Path { get; set; }
}
```

```jsonc
{
  "level": "info",
  "size": "0x40",
  "output": { "kind": "file", "path": "logs/run.log" },
}
```

```cs
var settings = OptionsBinder.Deserialize<Settings>(jsonc, "$schema")!;

OptionsValidator.ValidateValues(settings, "settings.jsonc");
OptionsValidator.ThrowIfMissingRequired(settings, "settings.jsonc");
```

`[Choice]` accepts the kebab case name of each enum member, ignoring case, plus any `[ChoiceAlias]` on a member. `ValidateValues` runs every such mark and reports a bad value with the file and the option's path. `ThrowIfMissingRequired` checks every `required` member and every `[RequiredWhen]` whose deciding option has 1 of the listed values. `ColonKeys.Expand` turns an `"output:kind"` key into the nested form before binding. A check of your own derives from `OptionValidationAttribute` and overrides `Validate` and `WriteSchema`.

### Capabilities

An options document may lack a value because the build it describes has no such thing. `[Capability]` groups the options one feature reads. A document declares the feature unavailable with a reason. The required check then passes over those options:

```cs
[Options]
public sealed class Widget
{
    [Capability("draw")]
    public required int? Canvas { get; set; }
}

var unavailable = new Dictionary<string, UnavailableCapability>
{
    ["draw"] = new() { State = "not-applicable", Reason = "This build has no canvas." },
};

OptionsValidator.ThrowIfMissingRequired(widget, "widget.jsonc", unavailable);
UnavailableCapability.ThrowIfUnavailable(unavailable, "draw", "canvas");
```

`State` is `not-applicable` when the build lacks the thing or `unresolved` when no one has measured it yet. `UnavailableCapability.Validate` returns a `Result` with the reason instead of throwing. An option marked with 2 capabilities is only passed over when both are unavailable.

### Schema export

`OptionsSchemaExporter.Export` writes the JSON schema of an options type from the same contract the binder uses, so the schema and the binder never disagree about which keys exist:

```cs
var schema = OptionsSchemaExporter.Export(typeof(Settings), "Widget settings", allowColonKeys: true);

File.WriteAllText("settings.schema.json", OptionsSchemaExporter.Minify(schema));
```

A `[Description]` on a member becomes its `description`. A `[Choice]` lists its spellings, a whole number allows both of its spellings and a type with a public static `WriteSchema(Utf8JsonWriter)` or `WriteRules(Utf8JsonWriter)` method adds its own. A document points its editor at the file with `"$schema"`.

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
