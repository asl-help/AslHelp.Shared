using AslHelp.Options;
using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace AslHelp.Tests.Options.Binding;

internal static class OptionsFixtures
{
    public static FixtureWidget CreateFull()
    {
        return new() { Kind = "beta", Size = 0x20, Parts = { Width = 0x4C0, Name = 0x48, Depth = 0x100 } };
    }

    public static FixtureEntry CreateEntry(string name)
    {
        return new() { Name = name, Hash = "00ff" };
    }
}

internal enum FixtureColor
{
    Red,
    Green,
}

// Gives each member but the last an alias, so a test can read a choice through either spelling.
internal enum FixtureLevel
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

[Options]
internal class FixtureBase
{
    public string? Title { get; set; }
}

internal sealed class FixtureLeaf
{
    public int? Anything { get; set; }
}

// `SetsRequiredMembers` lets the serializer bind a sparse document. `ThrowIfMissingRequired` still reads the keyword.
[Options]
[method: SetsRequiredMembers]
internal sealed class FixtureParts()
{
    [JsonPropertyName("full_width")]
    public required int? Width { get; set; }

    public int? Name { get; set; }

    // Requires this value for the `beta` kind only, because no other kind reads it.
    [JsonPropertyName("full_depth")]
    [RequiredWhen("kind", "beta")]
    public int? Depth { get; set; }
}

[Options]
internal sealed class FixtureWidget
{
    public FixtureColor? Color { get; set; }

    public string? Kind { get; set; }

    public FixtureParts Parts { get; } = new();

    // Requires this value for the green color only, which a choice decides by its spelling.
    [RequiredWhen("color", "green")]
    public string? Shade { get; set; }

    public required int? Size { get; set; }
}

[Options]
internal sealed class FixtureGadget
{
    public FixtureColor? Color { get; set; }

    public List<FixtureColor>? Colors { get; set; }

    public List<int>? Sizes { get; set; }
}

// Declares an entry of a list the way a game version does: a name, plus a hash or a size.
[Options]
[RequiredAnyOf("hash", "size")]
[method: SetsRequiredMembers]
internal sealed class FixtureEntry()
{
    [Pattern("^[0-9a-f]{4}$")]
    public string? Hash { get; set; }

    public required string? Name { get; set; }

    public int? Size { get; set; }
}

[Options]
internal sealed class FixtureCatalog
{
    public List<FixtureEntry?> Entries { get; set; } = [];

    public Dictionary<string, FixtureEntry?> Named { get; set; } = [];

    [Pattern("^[a-z]+$")]
    public List<string> Tags { get; set; } = [];
}

// Declares one member of each kind the serializer decides about: a renamed key, an ignored member, an opted-in
// field, a field left out, an inherited member, a section and a leaf object that is not a section.
[Options]
internal sealed class FixtureMembers : FixtureBase
{
    [JsonPropertyName("label")]
    public string? Name { get; set; }

    [JsonIgnore]
    public string? Ignored { get; set; }

    [JsonInclude]
    public int? IncludedField;

    public int? PlainField;

    public FixtureParts Parts { get; } = new();

    public FixtureLeaf? Leaf { get; set; }

    public List<FixtureLeaf>? Leaves { get; set; }

    public Dictionary<string, FixtureLeaf>? Named { get; set; }
}

[Options]
internal sealed class FixtureOpen
{
    public string? Retained { get; set; }

    [JsonExtensionData]
    public Dictionary<string, JsonElement>? AdditionalProperties { get; set; }
}

[Options]
internal sealed class FixtureChapters
{
    public bool? Enabled { get; set; }

    public string? Label { get; set; }
}

// Declares one member of each kind a colon key can reach: a section, a value, a list and a dictionary of sections, a
// dictionary of values, nested lists and the type itself.
[Options]
internal sealed class FixtureLayout
{
    public FixtureChapters? Chapters { get; set; }

    public FixtureLayout? Child { get; set; }

    public List<List<FixtureLayout>>? Grid { get; set; }

    public List<FixtureLayout>? Items { get; set; }

    public Dictionary<string, FixtureLayout>? Named { get; set; }

    public Dictionary<string, string>? Paths { get; set; }

    public string? Title { get; set; }
}

[Options]
internal sealed class FixtureOutput
{
    public string? Kind { get; set; }
}

// Decides required values through an alias, a path through a section and a field.
[Options]
internal sealed class FixtureDecider
{
    public FixtureLevel? Level { get; set; }

    [JsonInclude]
    [RequiredWhen("level", "info")]
    public string? Note;

    public FixtureOutput? Output { get; set; }

    [RequiredWhen("output.kind", "file")]
    public string? Path { get; set; }
}

[Options]
internal sealed class FixtureMisspelledDecider
{
    public FixtureOutput? Output { get; set; }

    [RequiredWhen("output.knd", "file")]
    public string? Path { get; set; }
}

[Options]
[RequiredAnyOf("missing")]
internal sealed class FixtureMisspelledAnyOf
{
    public string? Value { get; set; }
}

// Nests lists in lists and in a dictionary, whose innermost items follow the rules of their type.
[Options]
internal sealed class FixtureNested
{
    public List<List<FixtureEntry>> Grid { get; set; } = [];

    public Dictionary<string, List<FixtureEntry>> Groups { get; set; } = [];

    [Pattern("^[a-z]+$")]
    public List<List<string>> Words { get; set; } = [];
}

// Binds two members through converters of their own, which take whatever they read.
[Options]
internal sealed class FixtureConverted
{
    [JsonConverter(typeof(FixtureLeafConverter))]
    public FixtureLeaf? Leaf { get; set; }

    [JsonConverter(typeof(FixtureLengthConverter))]
    public int Length { get; set; }
}

internal sealed class FixtureLeafConverter : JsonConverter<FixtureLeaf>
{
    public override FixtureLeaf Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        reader.Skip();

        return new();
    }

    public override void Write(Utf8JsonWriter writer, FixtureLeaf value, JsonSerializerOptions options)
    {
        writer.WriteStartObject();
        writer.WriteEndObject();
    }
}

// Reads a string as its length, so a value the grammar of `int` refuses binds.
internal sealed class FixtureLengthConverter : JsonConverter<int>
{
    public override int Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        return reader.GetString()!.Length;
    }

    public override void Write(Utf8JsonWriter writer, int value, JsonSerializerOptions options)
    {
        writer.WriteStringValue(new string('x', value));
    }
}
