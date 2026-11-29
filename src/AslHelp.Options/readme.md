# AslHelp.Options

[![AslHelp.Options on NuGet](https://img.shields.io/nuget/vpre/AslHelp.Options?label=AslHelp.Options)](https://www.nuget.org/packages/AslHelp.Options)

AslHelp.Options is a small .NET library for options that bind from JSONC with checks and a schema. The other AslHelp packages read their settings with it.

## Install

```
dotnet add package AslHelp.Options
```

## Usage

### Options

An options type is a class marked `[Options]`. `OptionsBinder.Deserialize` binds a JSON document to it with camel case keys and refuses a key no member takes, so a typo fails instead of binding to nothing. An enum reads the kebab case name of each member, and an `int` reads a JSON number or a `"0x"` hex string:

```cs
[Options]
public sealed class Settings
{
    public Level? Level { get; set; }

    public required int Size { get; set; }

    public Output Output { get; set; } = new();

    public List<Target> Targets { get; set; } = [];
}

public enum Level
{
    Debug,

    [ChoiceAlias("info")]
    Information,

    Warning,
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

`Choice.TryParse` reads an enum from text that doesn't come from a document. `[ChoiceAlias]` gives an enum member another spelling, such as `info` for `Level.Information`. `ColonKeys.Expand(node, typeof(Settings))` turns an `"output:kind"` key into the nested form before binding. It works in every object of an `[Options]` type and leaves the keys of a dictionary whole, so a key such as `C:\Games` stays one key.

### Schema export

`OptionsSchemaExporter.Export` writes the JSON schema of an options type from the same contract the binder uses, so the schema and the binder never disagree about which keys exist:

```cs
var schema = OptionsSchemaExporter.Export(typeof(Settings), "Widget settings", allowColonKeys: true);

File.WriteAllText("settings.schema.json", schema.ToJsonString());
```

The schema states the rules the validator checks: the spellings of each enum, both spellings of an `int`, the required options and the rules of the marks. A `[Description]` on a member becomes its `description`. A document points its editor at the file with `"$schema"`.

## License

[0BSD](https://github.com/asl-help/AslHelp.Shared/blob/main/license.md)
