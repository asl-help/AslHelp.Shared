# AslHelp.Options

[![AslHelp.Options on NuGet](https://img.shields.io/nuget/vpre/AslHelp.Options?label=AslHelp.Options)](https://www.nuget.org/packages/AslHelp.Options)

A small .NET library for options that bind from JSON or JSONC.

- The whole document is checked and every [problem](#optionserrors) is returned at once
- Several [sources](#optionssource), such as a file and command line flags, bind to the same options
- A JSON [schema](#optionsschemaexporter) can be exported for an editor
- An [analyzer](#analyzer) warns about options that are declared wrong

```
dotnet add package AslHelp.Options --prerelease
```

## Usage

```cs
using AslHelp.Options;
using System.ComponentModel.DataAnnotations;

string path = "settings.jsonc";
var result = OptionsReader.Read<Settings>(File.ReadAllText(path), path);

if (!result.TryUnwrap(out var settings, out var error))
{
    Console.WriteLine(error.Message);
    return;
}

Console.WriteLine($"{settings.Level}, {settings.Size}, {settings.Output.Path}");

class Settings
{
    public Level Level { get; set; } = Level.Warning;

    [Range(1, 65536)]
    public required int Size { get; set; }

    public Output Output { get; set; } = new();
}

class Output
{
    public OutputKind Kind { get; set; }

    [RequiredWhen(nameof(Kind), OutputKind.File)]
    public string? Path { get; set; }
}

enum Level
{
    Debug,

    [ChoiceAlias("info")]
    Information,

    Warning,
}

enum OutputKind
{
    Console,
    File,
}
```

```jsonc
{
  // Comments and trailing commas are allowed.
  "level": "info",
  "size": "0x40",
  "output": { "kind": "file", "path": "logs/run.log" },
}
```

```
Information, 64, logs/run.log
```

## Documents

A key is the camel case name of a member or its `[JsonPropertyName]`. Keys match exactly and an unknown key is an error.

| Option type | Example | Description |
| --- | --- | --- |
| Integer | `64`, `"0x40"` | A whole number or a hex string. |
| Enum | `"debug-game"`, `"DebugGame"`, `3` | A member in kebab case or as in C#, an alias or a number. The letter case doesn't matter. |
| `[Flags]` enum | `["console", "file"]`, `"console, file"` | A list, or 1 string with commas. |
| Section | `"output": { "kind": "file" }`, `"output:kind": "file"` | An object, or a key with a colon for each option in it. |
| Dictionary | `{ "0x10": "start" }` | Integer and enum keys are written like integer and enum values. |

`HexNumber.TryParse` and `Choice.TryParse` read integers and enums the same way outside of a document.

## Attributes

| Attribute | Description |
| --- | --- |
| `[Range]` | The smallest and the largest number. |
| `[StringLength]` | The length of a string. |
| `[MinLength]`, `[MaxLength]` | The length of a string or the number of items. |
| `[RegularExpression]` | The pattern the whole string has to match. |
| `[RequiredWhen]` | The option is required when another option has 1 of the given values. |
| `[RequiredAnyOf]` | At least 1 of the given options of the type is required. |
| `[ChoiceAlias]` | Another name for an enum member. |
| `[Description]` | The description of an option or a type in the schema. |

Other validation attributes and `IValidatableObject` work too. A `required` member has to be set.

## `OptionsErrors`

```jsonc
{
  "level": "verbose",
  "outptu": { "kind": "file" },
}
```

```
settings.jsonc(2,12): 'level' must be one of debug, information, warning, info, not "verbose".
settings.jsonc(3,3): 'outptu' isn't an option. Options: level, size, output.
settings.jsonc(1,1): 'size' is required.
```

```cs
using AslHelp.Options.Errors;

if (error is OptionsErrors { Errors: var errors })
{
    foreach (var e in errors)
    {
        Console.WriteLine($"{e.Kind} at {e.Line}:{e.Column}");
    }
}
```

| `OptionsError` property | Description |
| --- | --- |
| `Kind` | The kind of problem, such as `UnknownKey`. |
| `Message` | The text of the problem, without its place. |
| `Path` | The option, such as `targets[0].hash`. |
| `Origin` | The name of the source, such as `settings.jsonc`. |
| `Line`, `Column` | The place in the document, or `null` when the source isn't JSON text. |

## `OptionsSource`

```cs
var result = OptionsReader.Read<Settings>(
    OptionsSource.Json(File.ReadAllText(path), path),
    OptionsSource.Text([new("size", "0x80"), new("output:kind", "console")], "command line"));
```

| `OptionsSource` method | Description |
| --- | --- |
| `Json` | A document as text, UTF-8 bytes or a `JsonElement`. |
| `Text` | Keys from the root with text values, such as command line flags. Repeat a key to add items to a list. |
| `Object` | An instance of the options type with only nullable members. A `null` member isn't set. |

A later source overrides the sources before it. Sections and dictionaries are merged. Lists and all other values are replaced. A required option can be set in any of the sources.

## `OptionsReaderSettings`

```cs
// Reuse the settings, because each instance caches what it builds for a type.
var readerSettings = new OptionsReaderSettings(new JsonSerializerOptions(OptionsReaderSettings.Default.Json)
{
    PropertyNameCaseInsensitive = true,
})
{
    AllowChoiceNumbers = false,
};

var result = OptionsReader.Read<Settings>(File.ReadAllText(path), path, readerSettings);
```

| `OptionsReaderSettings` property | Default | Description |
| --- | --- | --- |
| `AllowChoiceMemberNames` | `true` | An enum also takes its members as written in C#. |
| `AllowChoiceNumbers` | `true` | An enum also takes numbers. |
| `AllowNullDocument` | `false` | A `null` document reads as `null`. |
| `ChoiceNamingPolicy` | `KebabCaseLower` | How enum members are written. `null` keeps them as in C#. |
| `RegexMatchTimeout` | 2 seconds | How long a `[RegularExpression]` can take when its `MatchTimeoutInMilliseconds` is 0. |

These are the `JsonSerializerOptions` it reads, with the values in `OptionsReaderSettings.Default.Json` as defaults:

| `JsonSerializerOptions` property | Default | Description |
| --- | --- | --- |
| `AllowDuplicateProperties` | `true` | A key that is set twice takes the last value. |
| `AllowTrailingCommas` | `true` | A document can have trailing commas. |
| `Converters` | none | Reads a type with your own converter. |
| `IncludeFields` | `false` | Public fields are options too. |
| `MaxDepth` | 64 | How deep a value can nest. |
| `PropertyNameCaseInsensitive` | `false` | The keys of members match in any letter case. |
| `PropertyNamingPolicy` | `CamelCase` | The keys of members. |
| `ReadCommentHandling` | `Skip` | A document can have comments. `Disallow` turns them off. |
| `RespectNullableAnnotations` | `true` | `null` is an error unless the type is nullable, such as `string?`. |
| `RespectRequiredConstructorParameters` | `true` | A constructor parameter without a default is required. |
| `TypeInfoResolver` | reflection | Changes the members of a type. |
| `UnmappedMemberHandling` | `Disallow` | `Skip` ignores unknown keys. |

## Custom checks

```cs
using AslHelp.Options.Errors;

var result = OptionsReader.Read<Settings>(
    OptionsReaderSettings.Default,
    settings => settings.Size % 4096 == 0 ? [] : [OptionsError.Create("size", "'size' must be a multiple of 4096.")],
    OptionsSource.Json(File.ReadAllText(path), path));
```

```
settings.jsonc(4,11): 'size' must be a multiple of 4096.
```

## Several types in 1 document

```cs
var result = OptionsReader.Read(
    [typeof(PluginSettings), typeof(EngineSettings)],
    OptionsSource.Json(File.ReadAllText(path), path));
```

The result is a list with 1 value for each type. Each type takes its own keys from the root of the document.

## `OptionsSchemaExporter`

```cs
var schema = OptionsSchemaExporter.Export<Settings>("Settings");
File.WriteAllText("settings.schema.json", schema.ToJsonString());
```

```jsonc
{
  "$schema": "settings.schema.json",
  "size": 64,
}
```

Every document the reader takes is valid in the schema. The schema also takes some documents the reader doesn't, such as an unknown enum name.

## Analyzer

```cs
using AslHelp.Options;
using System.ComponentModel.DataAnnotations;

[Options]
public sealed class Settings
{
    [Range(1, 10)]
    public string? Name { get; set; }
}
```

```
Settings.cs(7,6): warning ASLOPT001: [Range] doesn't fit an option of type string.
```

The analyzer only checks types marked `[Options]`, so mark the type of each section too.

### ASLOPT001

`[Range]`, `[StringLength]`, `[MinLength]`, `[MaxLength]` or `[RegularExpression]` on an option of a type it doesn't fit.

### ASLOPT002

A negative length, a minimum length above the maximum, or length rules that can't all be met.

### ASLOPT003

`[Range]` bounds that aren't numbers, or a minimum above the maximum.

### ASLOPT004

A `[RegularExpression]` pattern that is empty, isn't valid or uses a construct that JavaScript reads differently.

### ASLOPT005

A `[JsonPropertyName]` that is empty or contains `:`.

### ASLOPT006

A `[ChoiceAlias]` that is empty, stands for a value of another enum, or is on an option without an enum or without the member it stands for.

### ASLOPT007

An enum without members, an empty `[JsonStringEnumMemberName]`, or 2 names or aliases that match in any letter case.

### ASLOPT008

A `[RequiredWhen]` that points at itself, an unknown member or a member of the wrong type, or has a wrong value or none.

### ASLOPT009

A `[RequiredAnyOf]` without members, or with a member the type doesn't have.

### ASLOPT010

A type that can't be read, such as a tuple, an interface, an abstract or polymorphic type, `DateOnly` or a dictionary with keys of type `object`. Also a `[JsonNumberHandling]` other than `Strict`, or `Populate` on an array.

## License

[0BSD](https://github.com/asl-help/AslHelp.Shared/blob/main/license.md)
