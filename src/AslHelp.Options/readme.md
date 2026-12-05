# AslHelp.Options

[![AslHelp.Options on NuGet](https://img.shields.io/nuget/vpre/AslHelp.Options?label=AslHelp.Options)](https://www.nuget.org/packages/AslHelp.Options)

AslHelp.Options is a small .NET library for options that bind from JSONC with checks and a schema.

## Install

```
dotnet add package AslHelp.Options
```

## Usage

### Options

An options type is a plain class, record or struct. `OptionsReader.Read` reads a JSONC document into it and returns a `Result<T>`. Every type the options type reaches is read by the same rules:

```cs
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

public sealed class Output
{
    public OutputKind Kind { get; set; }

    [RequiredWhen(nameof(Kind), OutputKind.File)]
    public string? Path { get; set; }
}

[RequiredAnyOf(nameof(Hash), nameof(Size))]
public sealed class Target
{
    [RegularExpression("[0-9a-fA-F]{64}")]
    public string? Hash { get; set; }

    [Range(1, int.MaxValue)]
    public int? Size { get; set; }
}
```

```jsonc
{
  "level": "info",
  "size": "0x40",
  "output:kind": "file",
  "output:path": "logs/run.log",
  "targets": [{ "size": 4096 }],
}
```

```cs
var result = OptionsReader.Read<Settings>(File.ReadAllText(path), Path.GetFileName(path));

if (!result.TryUnwrap(out var settings, out var error))
{
    Console.Error.WriteLine(error.Message);
    return 1;
}
```

The read checks the whole document before it binds anything, and a failed read returns every problem at once as an `OptionsErrors`, one line per problem:

```
settings.jsonc(3,12): 'level' must be one of debug, information, warning, info, not "verbose".
settings.jsonc(5,3): 'outptu' isn't an option. Options: level, size, output, targets.
settings.jsonc(1,1): 'size' is required.
```

Each `OptionsError` also has its `Kind`, its `Path` (such as `targets[0].hash`), its `Origin`, `Line` and `Column`. A read throws only for an invalid argument or an options type that's declared wrong, such as a `[Range]` on a string. The [analyzer](#analyzer) warns about such a type when you build.

These are the rules a document follows:

- Keys are the camel case names of the members or the text of their `[JsonPropertyName]`. They match exactly. A key that isn't an option is an error at every depth.
- A key such as `"output:kind"` sets `kind` in the section `output`.
- An integer takes a whole JSON number or a `"0x"` hex string such as `"0x40"`. The prefix and the digits take either case.
- A `double` or a `float` with an exponent past ±2147483647 is an error, such as `1e-2147483648`. A `decimal` fails for an exponent above 2147483647 or below -4294967295 as written.
- An enum takes the kebab case name of a member, such as `debug-game` for `DebugGame`, its C# name or an alias, in any ASCII letter case. It also takes a number, such as `3` or `"3"`, and names joined by commas, such as `"console, file"`.
- A `[Flags]` enum also takes a list of names, such as `["console", "file"]`.
- A dictionary key can have any type System.Text.Json reads as a key, such as `int`, `Guid` or `double`. An integer key also takes a `"0x"` hex string. An enum key takes what an enum takes.
- A `ValidationAttribute` on a class and `IValidatableObject.Validate` run on each bound object of the type.

The XML docs of `OptionsReader`, `OptionsSource` and the attributes have the rest of the rules. `Choice.TryParse` reads an enum from text that doesn't come from a document. `HexNumber.TryParse` reads a whole number or a `"0x"` hex string into a `long` or a `ulong`.

### Settings

```cs
// Create the settings once and reuse them, because each instance caches the contracts it builds.
static readonly OptionsReaderSettings ReaderSettings = new(new JsonSerializerOptions(OptionsReaderSettings.Default.Json)
{
    Converters = { new PointConverter() },
});

var result = OptionsReader.Read<Settings>(File.ReadAllText(path), path, ReaderSettings);
var schema = OptionsSchemaExporter.Export<Settings>("Settings", ReaderSettings);
```

| Option | Effect |
|---|---|
| `PropertyNamingPolicy` | The key of each member. |
| `PropertyNameCaseInsensitive` | Keys of members match in any letter case. Dictionary keys and `$schema` aren't affected. |
| `UnmappedMemberHandling` | `Skip` drops a key that isn't an option, unless its type is marked `Disallow`. |
| `AllowDuplicateProperties` | The last value of a key that is set twice wins. `false` makes it an error. |
| `MaxDepth` | How deep a value can nest. 0 means 64. |
| `ReadCommentHandling`, `AllowTrailingCommas` | Comments and trailing commas in a document. |
| `IncludeFields` | Public fields are options too. |
| `RespectNullableAnnotations` | A member, item or value takes `null` when its annotation allows it, such as `string?` or `List<string?>`. `false` takes `null` for every reference. |
| `RespectRequiredConstructorParameters` | A constructor parameter without a default is required. |
| `Converters`, `TypeInfoResolver` | A type with a converter is read as 1 value. A resolver changes the members. |
| `OptionsReaderSettings.AllowNullDocument` | A `null` document reads as `null` for a reference type. |
| `OptionsReaderSettings.ChoiceNamingPolicy` | The name of each enum member. `null` takes the C# names. |
| `OptionsReaderSettings.AllowChoiceMemberNames` | An enum also takes the C# name of a member. |
| `OptionsReaderSettings.AllowChoiceNumbers` | An enum also takes a number, also a number that isn't the value of any member. |

### Layered sources

`OptionsReader.Read<T>` also takes several sources. The first is the base and each later one overrides it, such as a checked-in file and the flags of one run:

```cs
var result = OptionsReader.Read<Settings>(
    OptionsSource.Json(File.ReadAllText(path), path),
    OptionsSource.Text([new("size", "0x80"), new("output:kind", "console")], "command line"));
```

- A section merges member by member, and a dictionary entry by entry. Every other value, a list too, is replaced whole. `null` is a value, so it replaces the value below it.
- The reader doesn't check a value that a later source replaces.
- A required member, `[RequiredWhen]` and `[RequiredAnyOf]` are judged on the merged result, so a member that only a flag sets counts as set.
- Each error names the source its value is in: `command line: 'size' has the text "big", which isn't a whole number or a "0x" hex string.`
- `OptionsSource.Json` takes the text, the UTF-8 bytes or a `JsonElement` of a document.
- `OptionsSource.Text` takes colon keys from the root with text values, as a command line passes them. Each text is converted by the member its key reaches.
- `OptionsSource.Text` adds an item to a list of single values for each pair of its key. A text that is a JSON array, such as `["a", "b"]`, adds each of its items.
- `OptionsSource.Text` takes `true` or `false` in any ASCII letter case for a `bool`.
- `OptionsSource.Object` takes the members of an instance that aren't `null`. An empty list counts as set and replaces the list of an earlier source, so a list has to be nullable to stay unset.

### Checks of your own

```cs
var result = OptionsReader.Read<Settings>(
    OptionsReaderSettings.Default,
    static settings => settings.Size % 4096 == 0 ? [] : [OptionsError.Create("size", "'size' must be a multiple of 4096.")],
    OptionsSource.Json(File.ReadAllText(path), Path.GetFileName(path)));
```

```
settings.jsonc(3,11): 'size' must be a multiple of 4096.
```

### Several types in one document

`OptionsReader.Read(types, source, overrides)` reads several options types that share the root object and returns a value of each in the order of the types. Each type takes the root keys it declares, and a root key that none of the types declares is an error. `OptionsSchemaExporter.Export(types, title)` exports the schema of such a document.

```cs
var result = OptionsReader.Read([typeof(PluginSettings), typeof(EngineSettings)], OptionsSource.Json(File.ReadAllText(path), path));
```

### Schema export

`OptionsSchemaExporter.Export<T>` writes the JSON schema of the documents `OptionsReader.Read<T>` reads, from the same contract the reader checks against:

```cs
var schema = OptionsSchemaExporter.Export<Settings>("Widget settings");

File.WriteAllText("settings.schema.json", schema.ToJsonString());
```

Every document the reader takes validates against the schema, colon keys included. A `[Description]` on a member or a type becomes its `description`. A document points its editor at the file with `"$schema"`.

<details>
<summary>Schema limits</summary>

The schema also takes these documents, but the reader doesn't:

- An integer dictionary key that is too big or too small for its type.
- An enum string or key that doesn't stand for a value of the enum. The schema lists the names for completion and takes any string.
- A missing `[RequiredWhen]` member whose enum sibling isn't written as a name, an alias or the number of the value.
- A pointer-sized integer that doesn't fit in a 32-bit process.
- A number that a validator compares with less precision than the reader.
- A dictionary key that System.Text.Json can't read when its type doesn't have a pattern, such as the key `x` of a `double` dictionary.
- A key that ends in a line feed. A validator that uses .NET regular expressions can match it with the pattern for a key.
- A number with an exponent that System.Text.Json on .NET Framework can't read, such as `1e-2147483648` for a `double`.

A `float`, `double` or `decimal` dictionary key such as `1e400` can read on 1 framework and fail on another, because the runtime reads its text.

JSON Schema doesn't say what happens when an object sets a key twice. The reader takes the last value of such a key, so a validator that reads another value can disagree with the reader about the document.

A key can have a letter outside ASCII. A reader on .NET can disagree about such a key with a schema exported on .NET Framework, and the other way around, because the 2 frameworks don't match the upper and lower case forms of some of those letters the same way.

</details>

### Analyzer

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

The package comes with an analyzer that checks each type marked `[Options]`. Mark a section type too to have its options checked.

#### ASLOPT001

`[Range]`, `[StringLength]`, `[MinLength]`, `[MaxLength]` or `[RegularExpression]` on an option of a type it doesn't fit.

#### ASLOPT002

A negative length, a minimum length above the maximum, or length rules that can't all be met.

#### ASLOPT003

`[Range]` bounds that aren't numbers, or a minimum above the maximum.

#### ASLOPT004

A pattern that is empty, isn't valid or uses a construct that JavaScript reads differently.

#### ASLOPT005

A `[JsonPropertyName]` that is empty or contains `:`.

#### ASLOPT006

A `[ChoiceAlias]` that is empty, stands for a value of another enum, or is on an option without an enum or without the member it stands for.

#### ASLOPT007

An enum without members, an empty `[JsonStringEnumMemberName]`, or 2 names or aliases that match in any letter case.

#### ASLOPT008

A `[RequiredWhen]` that points at itself, an unknown member or a sibling of the wrong type, or lists a wrong value or none.

#### ASLOPT009

A `[RequiredAnyOf]` without members, or with a member the type doesn't have.

#### ASLOPT010

A tuple, a polymorphic, interface or abstract type, a type that a read doesn't take such as `DateOnly`, a `[JsonNumberHandling]` other than `Strict`, Populate on an array, or a key of `object`, an array or `Nullable<T>`.

## License

[0BSD](https://github.com/asl-help/AslHelp.Shared/blob/main/license.md)
