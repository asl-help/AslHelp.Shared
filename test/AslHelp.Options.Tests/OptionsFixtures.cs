using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using RangeAttribute = System.ComponentModel.DataAnnotations.RangeAttribute;

namespace AslHelp.Options.Tests;

#pragma warning disable CA1812 // The serializer creates these types.

// A test-owned enum, so no type of AslHelp.Logging takes part.
internal enum Mode
{
    Trace,

    Debug,

    [ChoiceAlias("info")]
    Information,

    DebugGame,
}

[Flags]
internal enum Sinks
{
    None = 0,

    Console = 1,

    File = 2,

    Both = Console | File,

    Pipe = 4,
}

internal enum OutputKind
{
    Console,

    File,
}

internal enum Tiny : byte
{
    Low = 1,

    High = 200,
}

internal enum Server
{
    HTTPServer,

    [JsonStringEnumMemberName("plain.one")]
    Plain,
}

// The name differs from the C# name, so a document only reaches the member through the non-ASCII letter.
internal enum Umlaut
{
    [JsonStringEnumMemberName("\u00FCber")]
    Uber,
}

[JsonConverter(typeof(JsonStringEnumConverter))]
internal enum Owned
{
    FirstOwned,

    SecondOwned,
}

[Options]
internal sealed class Scalars
{
    public sbyte I8 { get; set; }

    public byte U8 { get; set; }

    public short I16 { get; set; }

    public ushort U16 { get; set; }

    public int I32 { get; set; }

    public uint U32 { get; set; }

    public long I64 { get; set; }

    public ulong U64 { get; set; }

    public nint Native { get; set; }

    public nuint NativeUnsigned { get; set; }

    public int? I32Nullable { get; set; }

    public double Ratio { get; set; }

    public double? RatioNullable { get; set; }

    public float Single { get; set; }

    public decimal Money { get; set; }

    public bool Enabled { get; set; }

    public bool? EnabledNullable { get; set; }

    public string Name { get; set; } = "";

    public string? NameNullable { get; set; }
}

[Description("A widget.")]
[Options]
internal sealed class Widget
{
    [Description("The lowest level to log.")]
    public Mode? Level { get; set; }

    public required int Size { get; set; }

    public Output Output { get; set; } = new();

    public List<Entry> Versions { get; set; } = [];

    public Dictionary<string, Entry> Named { get; set; } = [];

    public JsonElement? Any { get; set; }
}

internal sealed class Output
{
    public OutputKind Kind { get; set; } = OutputKind.Console;

    [RequiredWhen(nameof(Kind), OutputKind.File)]
    public string? Path { get; set; }
}

[RequiredAnyOf(nameof(Hash), nameof(MemorySize))]
internal sealed class Entry
{
    [RegularExpression("[0-9a-fA-F]{64}")]
    public string? Hash { get; set; }

    [Range(1, int.MaxValue)]
    public int? MemorySize { get; set; }

    public required string Version { get; set; }
}

internal sealed class Getters
{
    public Section Section { get; } = new();

    public List<int> Numbers { get; } = [1];

    public Dictionary<string, int> Map { get; } = [];

    public List<int> Preset { get; set; } = [1];

    public int Count => Numbers.Count;

    public int[] Fixed { get; } = [];

    [JsonObjectCreationHandling(JsonObjectCreationHandling.Replace)]
    public Section Replaced { get; } = new();
}

internal sealed class FilledGetters
{
    public Dictionary<string, int> Map { get; } = new() { ["a"] = 1, ["b"] = 2 };
}

internal sealed class Section
{
    public int A { get; set; }
}

internal sealed record Rec(
    int A,
    string B = "d");

internal struct Point
{
    public int X { get; set; }

    public int Y { get; set; }
}

internal sealed class Open
{
    public int A { get; set; }

    public Section Inner { get; set; } = new();

    [JsonExtensionData]
    public Dictionary<string, JsonElement> Rest { get; set; } = [];
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Skip)]
internal sealed class Skipping
{
    public int A { get; set; }
}

internal sealed class Guarded
{
    public int A { get; set; }

    public Closed Closed { get; set; } = new();
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed class Closed
{
    public int B { get; set; }
}

internal sealed class Tree
{
    public string? Name { get; set; }

    public Tree? Child { get; set; }

    public List<Tree> Kids { get; set; } = [];
}

internal sealed class Keys
{
    public Dictionary<int, string> Ports { get; set; } = [];

    public Dictionary<ulong, string> Big { get; set; } = [];

    public Dictionary<Guid, string> Ids { get; set; } = [];

    public Dictionary<Mode, int> Levels { get; set; } = [];

    public Dictionary<string, List<int>> Map { get; set; } = [];

    public Dictionary<double, string> Ratios { get; set; } = [];

    public Dictionary<string, string> Settings { get; set; } = [];

    public Dictionary<Sinks, int> Targets { get; set; } = [];
}

internal sealed class Choices
{
    public Mode Level { get; set; }

    public Mode? LevelNullable { get; set; }

    public Sinks Sinks { get; set; }

    public Tiny Tiny { get; set; } = Tiny.Low;

    public Server Server { get; set; }

    public Umlaut Umlaut { get; set; }

    public Owned Owned { get; set; }
}

internal sealed class Foreign
{
    [ChoiceAlias(DayOfWeek.Monday, "mon")]
    [ChoiceAlias(DayOfWeek.Tuesday, "tue")]
    public DayOfWeek Day { get; set; }

    public DayOfWeek Plain { get; set; }

    [ChoiceAlias(DayOfWeek.Monday, "mon")]
    public DayOfWeek? Maybe { get; set; }

    [ChoiceAlias(DayOfWeek.Monday, "mon")]
    public List<DayOfWeek> Days { get; set; } = [];

    [ChoiceAlias(DayOfWeek.Monday, "mon")]
    public Dictionary<DayOfWeek, int> ByDay { get; set; } = [];

    [ChoiceAlias(Mode.Debug, "dbg")]
    public Mode Mixed { get; set; }
}

internal sealed record ForeignRecord(
    [ChoiceAlias(DayOfWeek.Monday, "mon")] DayOfWeek Day);

internal sealed class Lists
{
    public List<string> Names { get; set; } = [];

    public List<int?> Maybe { get; set; } = [];

    public List<List<int>> Grid { get; set; } = [];

    public int[] Array { get; set; } = [];

    public HashSet<int> Set { get; set; } = [];

    public Dictionary<string, int?> Counts { get; set; } = [];

    public IList<int> Interface { get; set; } = [];

}

internal sealed class Nulls
{
    public string[] Array { get; set; } = [];

    public Dictionary<string, string> Labels { get; set; } = [];

    public NameList Loose { get; set; } = [];

    public string?[] MaybeArray { get; set; } = [];

    public Dictionary<string, List<string?>> MaybeGroups { get; set; } = [];

    public List<List<string?>> MaybeGrid { get; set; } = [];

    public Dictionary<string, string?> MaybeLabels { get; set; } = [];

    public List<string?> MaybeNames { get; set; } = [];

    public List<string>? Names { get; set; }
}

// Derives from a list of strings, so a member of this type doesn't have an annotation for the items.
internal sealed class NameList : List<string>;

internal sealed record NullsRecord(
    List<string?> Names);

internal sealed class Leaves
{
    public DateTime When { get; set; }

    public Guid Id { get; set; }

    public Uri? Link { get; set; }

    public TimeSpan Span { get; set; }

    public Version? Version { get; set; }

    public byte[]? Bytes { get; set; }

    public char Letter { get; set; }

    [JsonConverter(typeof(StrictTextConverter))]
    public string? Converted { get; set; }
}

internal sealed class Untyped
{
    public object? Value { get; set; }

    public JsonElement Element { get; set; }

    public JsonNode? Node { get; set; }
}

internal sealed class Nodes
{
    public JsonObject? Obj { get; set; }

    public JsonArray? Arr { get; set; }

    public JsonValue? Val { get; set; }

    public List<object> Items { get; set; } = [];

    [JsonConverter(typeof(JsonStringEnumConverter))]
    public Mode Mode { get; set; }
}

internal sealed class Ruled
{
    [RegularExpression("[0-9a-f]+")]
    public string? Hash { get; set; }

    [RegularExpression("[0-9a-f]+")]
    public List<string> Hashes { get; set; } = [];

    [Range(1, 10)]
    public int? Size { get; set; }

    [Range(0.1, 2.5)]
    public double? Ratio { get; set; }

    [StringLength(4, MinimumLength = 1)]
    public string? Name { get; set; }

    [MinLength(1)]
    [MaxLength(3)]
    public List<int>? Items { get; set; }

    [Required]
    public string? Title { get; set; }

    [EvenNumber]
    public int? Even { get; set; }
}

internal sealed class SetsRequired
{
    [SetsRequiredMembers]
    public SetsRequired()
    {
    }

    public required int Size { get; set; }
}

// Reads a string and fails with a message of its own for the text "bad".
internal sealed class StrictTextConverter : JsonConverter<string>
{
    public override string Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        string text = reader.GetString() ?? throw new JsonException();
        return text == "bad" ? throw new JsonException("my own message") : text;
    }

    public override void Write(Utf8JsonWriter writer, string value, JsonSerializerOptions options)
    {
        writer.WriteStringValue(value);
    }
}

[AttributeUsage(AttributeTargets.Property)]
internal sealed class EvenNumberAttribute : ValidationAttribute
{
    public override bool IsValid(object? value)
    {
        return value is not int number || number % 2 == 0;
    }

    public override string FormatErrorMessage(string name)
    {
        return $"{name} must be even.";
    }
}

// Refuses every value it gets, so a case shows whether the attribute ran.
[AttributeUsage(AttributeTargets.Property)]
internal sealed class RefuseAttribute : ValidationAttribute
{
    public override bool IsValid(object? value)
    {
        return value is null;
    }

    public override string FormatErrorMessage(string name)
    {
        return $"{name} is refused.";
    }
}

internal sealed class Refused
{
    [Refuse]
    public Dictionary<string, int>? Map { get; set; }

    [Refuse]
    public Section? Inner { get; set; }

    [Refuse]
    public Point? Point { get; set; }

    [Refuse]
    public List<int>? List { get; set; }
}

internal sealed class AuthorRequired
{
    [Required(ErrorMessage = "{0} needs a title.")]
    public string? Title { get; set; }
}

internal sealed class NoOptions;

internal sealed class HoldsNoOptions
{
    public NoOptions Inner { get; set; } = new();
}

internal sealed class Demands
{
    public required string? Name { get; set; }

    [JsonRequired]
    public int Count { get; set; }
}

#pragma warning disable CA1051 // The field is an option on purpose.

internal sealed class Shapes
{
    [JsonInclude]
    public int Field;

    [JsonIgnore]
    public int Ignored { get; set; }

    public int Fixed { get; } = 3;

    [JsonPropertyName("renamed-key")]
    public int Renamed { get; set; }

    [JsonInclude]
    public int Hidden { get; private set; }

    public int Init { get; init; }

    public Point Point { get; set; }

    public Plain Plain { get; set; } = new();
}

#pragma warning restore CA1051

// A nested type with no mark of any kind, which is checked like every other type the root reaches.
internal sealed class Plain
{
    public int A { get; set; }
}

internal sealed class Nest
{
    public Dictionary<string, Holder> Map { get; set; } = [];

    public List<Holder> Items { get; set; } = [];

    public Holder Holder { get; set; } = new();
}

internal sealed class Holder
{
    public Output Output { get; set; } = new();

    public Entry? Entry { get; set; }
}

internal sealed class NeedsSection
{
    public required Output Output { get; set; }
}

internal sealed class Lenient
{
    [Required(AllowEmptyStrings = true)]
    public string? Note { get; set; }
}

internal sealed class Deciders
{
    public Mode Mode { get; set; }

    [RequiredWhen(nameof(Mode), Mode.Information)]
    public string? A { get; set; }

    public bool Flag { get; set; }

    [RequiredWhen(nameof(Flag), true)]
    public string? B { get; set; }

    public string? Kind { get; set; }

    [RequiredWhen(nameof(Kind), "x")]
    public string? C { get; set; }
}

internal sealed class DefaultDecider
{
    public OutputKind Kind { get; set; } = OutputKind.File;

    [RequiredWhen(nameof(Kind), OutputKind.File)]
    public string? Path { get; set; }
}

[RequiredAnyOf(nameof(A), nameof(B))]
internal sealed class Either
{
    public int A { get; set; }

    public int B { get; set; }
}

internal sealed record RangedRecord(
    [Range(1, 10)] int Size);

internal class BaseRuled
{
    [Range(1, 10)]
    public virtual int Size { get; set; }
}

internal sealed class DerivedRuled : BaseRuled
{
    public override int Size { get; set; }
}

internal sealed class Bounded
{
    [RegularExpression("a|ab")]
    public string? Alternation { get; set; }

    [RegularExpression("\\d+")]
    public string? Digits { get; set; }

    [RegularExpression("[a-z]+", ErrorMessage = "{0} must be lowercase.")]
    public string? Lower { get; set; }

    [RegularExpression("(x+x+)+y", MatchTimeoutInMilliseconds = 50)]
    public string? Slow { get; set; }

    [Range(1, 10)]
    public ulong? Wide { get; set; }

    [Range(1, 10)]
    public nint? NativeSize { get; set; }

    [Range(typeof(decimal), "0.5", "1.5")]
    public decimal? Money { get; set; }

    [Range(1, 10)]
    public List<int> Sizes { get; set; } = [];

    [MinLength(2)]
    [MaxLength(3)]
    public string? Code { get; set; }

    [MinLength(1)]
    public Dictionary<string, int>? Tags { get; set; }

    [MinLength(1)]
    public HashSet<int>? Ids { get; set; }

    [RegularExpression("a\\sb")]
    public string? Spaced { get; set; }

    [RegularExpression("a.b")]
    public string? Dotted { get; set; }
}

internal sealed class Bounds
{
    [Range(0.1, 0.3)]
    public decimal? Money { get; set; }

    [Range(double.NegativeInfinity, 5.0)]
    public double? AtMost { get; set; }

    [Range(1.5, 2.5)]
    public double? Ratio { get; set; }

    public double Largest { get; set; } = double.MaxValue;

    [Range(0.0, double.MaxValue)]
    public double? NotNegative { get; set; }
}

internal sealed class Tool
{
    public required string Output { get; set; }

    [Range(1, 4096)]
    public int? Size { get; set; }

    public Log Log { get; set; } = new();

    public List<string> Profiles { get; set; } = [];

    public Dictionary<string, Entry> Named { get; set; } = [];

    public Mode? Mode { get; set; }

    public Sinks Sinks { get; set; }

    public bool Enabled { get; set; }

    public double? Ratio { get; set; }

    public Guid? Id { get; set; }

    public List<Entry> Versions { get; set; } = [];
}

internal sealed class Log
{
    public Mode? Level { get; set; }

    public string? Path { get; set; }
}

// Refuses a positive value in its setter, which the reader doesn't check.
internal sealed class SetterThrows
{
    public int Value
    {
        get;
        set => field = value <= 0 ? value : throw new ArgumentOutOfRangeException(nameof(value));
    }
}
