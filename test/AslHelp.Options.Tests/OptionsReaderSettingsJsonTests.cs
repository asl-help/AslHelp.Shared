using AslHelp.Options.Contracts;
using AslHelp.Options.Errors;
using NUnit.Framework;
using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace AslHelp.Options.Tests;

[TestFixture]
public class OptionsReaderSettingsJsonTests
{
    private static readonly OptionsReaderSettings _hexSettings = new(With(new HexIntegerConverter()));

    private static readonly OptionsReaderSettings _plainSettings = new(new JsonSerializerOptions());

    // A converter of the settings for a whole number reads the member, as System.Text.Json reads it with the same options.
    [Test]
    public void Read_ConverterOfTheSettingsForAWholeNumber_BindsThroughIt()
    {
        var counter = OptionsReader.Read<Counter>("""{"count":"#10"}""", "a.jsonc", _hexSettings).Unwrap();
        var expected = JsonSerializer.Deserialize<Counter>("""{"count":"#10"}""", _hexSettings.Json)!;
        var error = ((OptionsErrors)OptionsReader.Read<Counter>("""{"count":"#10"}""", "a.jsonc").UnwrapErr()).Errors.Single();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(counter.Count, Is.EqualTo(expected.Count).And.EqualTo(16));
            Assert.That((error.Kind, error.Path), Is.EqualTo((OptionsErrorKind.InvalidNumber, "count")));
        }
    }

    // A converter of the settings for a string reads the values of a dictionary, while its keys keep the reader of keys.
    [Test]
    public void Read_ConverterOfTheSettingsForAString_ReadsTheValuesOfAStringKeyedDictionary()
    {
        OptionsReaderSettings settings = new(With(new TrimmingStringConverter()));

        var labels = OptionsReader.Read<Labels>("""{"names":{" a ":" b "}}""", "a.jsonc", settings).Unwrap();
        var expected = JsonSerializer.Deserialize<Labels>("""{"names":{" a ":" b "}}""", settings.Json)!;

        Assert.That(labels.Names, Is.EqualTo(expected.Names).And.EqualTo(new Dictionary<string, string> { [" a "] = "b" }));
    }

    // A converter of the settings for the type of the read reads the whole document.
    [Test]
    public void Read_ConverterOfTheSettingsForTheRootType_BindsTheWholeDocument()
    {
        OptionsReaderSettings settings = new(With(new SizeConverter()));

        var size = OptionsReader.Read<Size>("\"3x4\"", "a.jsonc", settings).Unwrap();

        Assert.That((size.Width, size.Height), Is.EqualTo((3, 4)));
    }

    // A converter of the settings for a struct also reads a nullable member of that struct, null included.
    [Test]
    public void Read_ConverterOfTheSettingsForAStruct_ReadsANullableMember()
    {
        OptionsReaderSettings settings = new(With(new SizeConverter()));

        var set = OptionsReader.Read<Frame>("""{"extent":"3x4"}""", "a.jsonc", settings).Unwrap();
        var unset = OptionsReader.Read<Frame>("""{"extent":null}""", "a.jsonc", settings).Unwrap();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(set.Extent, Is.EqualTo(new Size(3, 4)));
            Assert.That(unset.Extent, Is.Null);
        }
    }

    // An object source writes a typed member through the converter of the settings. A later source replaces it.
    [Test]
    public void Read_ObjectSourceWithAConvertedMember_WritesItThroughTheConverter()
    {
        OptionsReaderSettings settings = new(With(new SizeConverter()));
        Frame instance = new() { Extent = new Size(1, 2) };

        var kept = OptionsReader.Read<Frame>(settings, OptionsSource.Object(instance, "code")).Unwrap();
        var replaced = OptionsReader.Read<Frame>(
            settings,
            OptionsSource.Object(instance, "code"),
            OptionsSource.Json("""{"extent":"5x6"}""", "a.jsonc")).Unwrap();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(kept.Extent, Is.EqualTo(new Size(1, 2)));
            Assert.That(replaced.Extent, Is.EqualTo(new Size(5, 6)));
        }
    }

    // The string enum converter of the settings reads the C# spelling of a member, which the preset doesn't read.
    [Test]
    public void Read_StringEnumConverterOfTheSettings_ReadsMemberNames()
    {
        OptionsReaderSettings settings = new(With(new JsonStringEnumConverter()));

        var withConverter = OptionsReader.Read<Mover>("""{"speed":"VeryFast"}""", "a.jsonc", settings).Unwrap();
        var error = ((OptionsErrors)OptionsReader.Read<Mover>("""{"speed":"VeryFast"}""", "a.jsonc").UnwrapErr()).Errors.Single();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(withConverter.Speed, Is.EqualTo(Speed.VeryFast));
            Assert.That((error.Kind, error.Path), Is.EqualTo((OptionsErrorKind.UnknownChoice, "speed")));
        }
    }

    // Plain options keep the C# spelling of each key in the read and in the schema.
    [Test]
    public void Read_PlainOptions_UsesTheCSharpNames()
    {
        var counter = OptionsReader.Read<Counter>("""{"Count":3}""", "a.jsonc", _plainSettings).Unwrap();
        var schema = OptionsSchemaExporter.Export<Counter>("Counter", _plainSettings);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(counter.Count, Is.EqualTo(3));
            Assert.That(schema["properties"]!.AsObject().Select(static property => property.Key), Does.Contain("Count").And.No.Contain("count"));
        }
    }

    // The reader refuses an unknown key under plain options too, as the constructor documents.
    [Test]
    public void Read_PlainOptionsWithAnUnknownKey_ReturnsUnknownKey()
    {
        var error = ((OptionsErrors)OptionsReader.Read<Counter>("""{"count":3}""", "a.jsonc", _plainSettings).UnwrapErr()).Errors.Single();

        Assert.That((error.Kind, error.Path), Is.EqualTo((OptionsErrorKind.UnknownKey, "count")));
    }

    // A read-only instance such as the default options of System.Text.Json is copied, not refused.
    [Test]
    public void Constructor_ReadOnlyOptions_CopiesThem()
    {
        OptionsReaderSettings settings = new(JsonSerializerOptions.Default);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(settings.Json, Is.Not.SameAs(JsonSerializerOptions.Default));
            Assert.That(OptionsReader.Read<Counter>("""{"Count":1}""", "a.jsonc", settings).Unwrap().Count, Is.EqualTo(1));
        }
    }

    // A missing constructor parameter takes its default when the options don't require it, as System.Text.Json reads it.
    [Test]
    public void Read_RespectRequiredConstructorParametersOff_BindsTheDefaultOfAMissingParameter()
    {
        JsonSerializerOptions json = new(OptionsReaderSettings.Default.Json) { RespectRequiredConstructorParameters = false };
        OptionsReaderSettings settings = new(json);

        var pair = OptionsReader.Read<Pair>("""{"left":1}""", "a.jsonc", settings).Unwrap();
        var expected = JsonSerializer.Deserialize<Pair>("""{"left":1}""", settings.Json)!;
        var required = OptionsSchemaExporter.Export<Pair>("Pair", settings)["required"];

        using (Assert.EnterMultipleScope())
        {
            Assert.That(pair, Is.EqualTo(expected).And.EqualTo(new Pair(1, 0)));
            Assert.That(required, Is.Null);
        }
    }

    // A missing constructor parameter stays an error under the preset, which requires it.
    [Test]
    public void Read_RespectRequiredConstructorParametersOn_ReturnsMissingRequired()
    {
        var error = ((OptionsErrors)OptionsReader.Read<Pair>("""{"left":1}""", "a.jsonc").UnwrapErr()).Errors.Single();

        Assert.That((error.Kind, error.Path), Is.EqualTo((OptionsErrorKind.MissingRequired, "right")));
    }

    // The reader refuses null for a string member whatever RespectNullableAnnotations is set to, as the constructor documents.
    [Test]
    public void Read_RespectNullableAnnotationsOff_ReturnsNullNotAllowed()
    {
        OptionsReaderSettings settings = new(new JsonSerializerOptions(OptionsReaderSettings.Default.Json) { RespectNullableAnnotations = false });

        var error = ((OptionsErrors)OptionsReader.Read<Named>("""{"name":null}""", "a.jsonc", settings).UnwrapErr()).Errors.Single();

        Assert.That((error.Kind, error.Path), Is.EqualTo((OptionsErrorKind.NullNotAllowed, "name")));
    }

    // A public field is a member when the options include fields and an unknown key otherwise.
    [Test]
    public void Read_IncludeFields_BindsAPublicField()
    {
        OptionsReaderSettings settings = new(new JsonSerializerOptions(OptionsReaderSettings.Default.Json) { IncludeFields = true });

        var fielded = OptionsReader.Read<Fielded>("""{"count":2}""", "a.jsonc", settings).Unwrap();
        var error = ((OptionsErrors)OptionsReader.Read<Fielded>("""{"count":2}""", "a.jsonc").UnwrapErr()).Errors.Single();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(fielded.Count, Is.EqualTo(2));
            Assert.That((error.Kind, error.Path), Is.EqualTo((OptionsErrorKind.UnknownKey, "count")));
        }
    }

    // A public field of an object source is written when the options include fields.
    [Test]
    public void Read_ObjectSourceWithIncludeFields_WritesThePublicField()
    {
        OptionsReaderSettings settings = new(new JsonSerializerOptions(OptionsReaderSettings.Default.Json) { IncludeFields = true });

        var fielded = OptionsReader.Read<Fielded>(settings, OptionsSource.Object(new Fielded { Count = 7 }, "code")).Unwrap();

        Assert.That(fielded.Count, Is.EqualTo(7));
    }

    // A modifier of the caller's resolver renames a key for the read and the schema alike.
    [Test]
    public void Read_ResolverModifierOfTheSettings_RenamesTheKey()
    {
        DefaultJsonTypeInfoResolver resolver = new() { Modifiers = { RenameCount } };
        OptionsReaderSettings settings = new(new JsonSerializerOptions(OptionsReaderSettings.Default.Json) { TypeInfoResolver = resolver });

        var counter = OptionsReader.Read<Counter>("""{"total":4}""", "a.jsonc", settings).Unwrap();
        var schema = OptionsSchemaExporter.Export<Counter>("Counter", settings);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(counter.Count, Is.EqualTo(4));
            Assert.That(schema["properties"]!.AsObject().Select(static property => property.Key), Does.Contain("total").And.No.Contain("count"));
        }
    }

    // A length rule on a string that a converter of the settings reads is refused with the converter as the reason.
    [Test]
    public void Get_StringLengthOnAConvertedString_ThrowsWithTheConverterAsTheReason()
    {
        OptionsReaderSettings settings = new(With(new TrimmingStringConverter()));
        string expected = SR.FormatContractRuleOnConvertedType("Trimmed.Name", "StringLength", "string");

        Assert.That(() => RootContract.Get(typeof(Trimmed), settings), Throws.InvalidOperationException.With.Message.EqualTo(expected));
    }

    // The document replaces the list a settable member starts with, even when the options prefer to populate it.
    [Test]
    public void Read_PreferredPopulate_ReplacesTheList()
    {
        JsonSerializerOptions json = new(OptionsReaderSettings.Default.Json) { PreferredObjectCreationHandling = JsonObjectCreationHandling.Populate };
        OptionsReaderSettings settings = new(json);

        var targets = OptionsReader.Read<Targets>("""{"names":["b"]}""", "a.jsonc", settings).Unwrap();

        Assert.That(targets.Names, Is.EqualTo(["b"]));
    }

    // Keys that only differ in letter case stay 2 members, because the reader matches keys exactly.
    [Test]
    public void Read_PropertyNameCaseInsensitive_KeepsKeysThatDifferInCaseApart()
    {
        JsonSerializerOptions json = new(OptionsReaderSettings.Default.Json) { PropertyNameCaseInsensitive = true };
        OptionsReaderSettings settings = new(json);

        var cased = OptionsReader.Read<Cased>("""{"size":1,"SIZE":2}""", "a.jsonc", settings).Unwrap();

        Assert.That((cased.Size, cased.Loud), Is.EqualTo((1, 2)));
    }

    // A null JsonSerializerOptions throws an ArgumentNullException for `json`.
    [Test]
    public void Constructor_Null_ThrowsArgumentNull()
    {
        Assert.That(
            () => new OptionsReaderSettings(null!),
            Throws.ArgumentNullException.With.Property(nameof(ArgumentException.ParamName)).EqualTo("json"));
    }

    // Every overload that takes settings throws an ArgumentNullException for `settings`.
    [Test]
    public void ReadAndExport_NullSettings_ThrowArgumentNull()
    {
        OptionsReaderSettings settings = null!;
        Type[] types = [typeof(Counter)];
        byte[] utf8 = Encoding.UTF8.GetBytes("{}");
        using var document = JsonDocument.Parse("{}");
        var element = document.RootElement;
        var source = OptionsSource.Json("{}", "a.jsonc");

        string?[] paramNames =
        [
            ParamNameOf(() => OptionsReader.Read<Counter>("{}", "a.jsonc", settings)),
            ParamNameOf(() => OptionsReader.Read<Counter>(utf8, "a.jsonc", settings)),
            ParamNameOf(() => OptionsReader.Read<Counter>(element, "a.jsonc", settings)),
            ParamNameOf(() => OptionsReader.Read<Counter>(settings, source)),
            ParamNameOf(() => OptionsReader.Read(settings, types, source)),
            ParamNameOf(() => OptionsSchemaExporter.Export<Counter>("Counter", settings)),
            ParamNameOf(() => OptionsSchemaExporter.Export(types, "Counter", settings)),
        ];

        Assert.That(paramNames, Is.All.EqualTo("settings"));
    }

    // An infinite timeout of the settings reaches a pattern whose attribute sets 0.
    [Test]
    public void Get_RegexMatchTimeoutInfinite_UsesNoLimit()
    {
        OptionsReaderSettings settings = new() { RegexMatchTimeout = Regex.InfiniteMatchTimeout };
        var root = (ObjectContract)RootContract.Get(typeof(Coded), settings).Root;

        bool found = root.TryGetMember("code", out var member);

        Assert.That(found ? member.ItemRules.OfType<PatternRule>().Single().Regex.MatchTimeout : default, Is.EqualTo(Regex.InfiniteMatchTimeout));
    }

    // A negative timeout throws on every read and export, because a failed build isn't cached.
    [Test]
    public void ReadAndExport_RegexMatchTimeoutNegative_ThrowEveryTime()
    {
        OptionsReaderSettings settings = new() { RegexMatchTimeout = TimeSpan.FromMilliseconds(-5) };

        using (Assert.EnterMultipleScope())
        {
            Assert.That(() => OptionsReader.Read<Coded>("{}", "a.jsonc", settings), Throws.TypeOf<ArgumentOutOfRangeException>());
            Assert.That(() => OptionsReader.Read<Coded>("{}", "a.jsonc", settings), Throws.TypeOf<ArgumentOutOfRangeException>());
            Assert.That(() => OptionsSchemaExporter.Export<Coded>("Coded", settings), Throws.TypeOf<ArgumentOutOfRangeException>());
        }
    }

    // The timeout of the settings doesn't reach a type without a pattern, so a read with a negative timeout succeeds.
    [Test]
    public void Read_RegexMatchTimeoutNegativeWithoutAPattern_Reads()
    {
        OptionsReaderSettings settings = new() { RegexMatchTimeout = TimeSpan.FromMilliseconds(-5) };

        Assert.That(OptionsReader.Read<Counter>("""{"count":1}""", "a.jsonc", settings).Unwrap().Count, Is.EqualTo(1));
    }

    // Threads that build the contracts of new settings at once all read the same value.
    [Test]
    public void Read_ManyThreadsOnNewSettings_AllRead()
    {
        OptionsReaderSettings settings = new(With(new SizeConverter()));
        var extents = new Size?[32];

        Parallel.For(0, extents.Length, i => extents[i] = OptionsReader.Read<Frame>("""{"extent":"3x4"}""", "a.jsonc", settings).Unwrap().Extent);

        Assert.That(extents, Is.All.EqualTo(new Size(3, 4)));
    }

    // The read of several types under settings keeps its contract apart from the same read under the preset.
    [Test]
    public void Read_SeveralTypesUnderTwoSettings_EachUsesItsOwnContract()
    {
        Type[] types = [typeof(Counter), typeof(Frame)];
        OptionsReaderSettings settings = new(With(new SizeConverter()));
        var source = OptionsSource.Json("""{"count":1,"extent":"3x4"}""", "a.jsonc");

        var values = OptionsReader.Read(settings, types, source).Unwrap();
        var error = ((OptionsErrors)OptionsReader.Read(types, source).UnwrapErr()).Errors.Single();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(((Frame)values[1]).Extent, Is.EqualTo(new Size(3, 4)));
            Assert.That((error.Kind, error.Path), Is.EqualTo((OptionsErrorKind.TypeMismatch, "extent")));
        }
    }

    private static JsonSerializerOptions With(JsonConverter converter)
    {
        return new(OptionsReaderSettings.Default.Json) { Converters = { converter } };
    }

    private static string? ParamNameOf(Action code)
    {
        return Assert.Throws<ArgumentNullException>(code).ParamName;
    }

    private static void RenameCount(JsonTypeInfo typeInfo)
    {
        if (typeInfo.Type == typeof(Counter))
        {
            typeInfo.Properties.Single().Name = "total";
        }
    }
}

file enum Speed
{
    Slow,
    VeryFast,
}

file readonly record struct Size(
    int Width,
    int Height);

file sealed record Pair(
    int Left,
    int Right);

file sealed class HexIntegerConverter : JsonConverter<int>
{
    public override int Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        return reader.TokenType == JsonTokenType.String
            ? Convert.ToInt32(reader.GetString()!.TrimStart('#'), 16)
            : reader.GetInt32();
    }

    public override void Write(Utf8JsonWriter writer, int value, JsonSerializerOptions options)
    {
        writer.WriteStringValue(FormattableString.Invariant($"#{value:X}"));
    }
}

file sealed class TrimmingStringConverter : JsonConverter<string>
{
    public override string Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        return reader.GetString()!.Trim();
    }

    public override void Write(Utf8JsonWriter writer, string value, JsonSerializerOptions options)
    {
        writer.WriteStringValue(value);
    }
}

file sealed class SizeConverter : JsonConverter<Size>
{
    public override Size Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        string[] parts = reader.GetString()!.Split('x');
        return new(int.Parse(parts[0], CultureInfo.InvariantCulture), int.Parse(parts[1], CultureInfo.InvariantCulture));
    }

    public override void Write(Utf8JsonWriter writer, Size value, JsonSerializerOptions options)
    {
        writer.WriteStringValue(FormattableString.Invariant($"{value.Width}x{value.Height}"));
    }
}

file sealed class Counter
{
    public int Count { get; set; }
}

file sealed class Labels
{
    public Dictionary<string, string>? Names { get; set; }
}

file sealed class Frame
{
    public Size? Extent { get; set; }
}

file sealed class Mover
{
    public Speed Speed { get; set; }
}

file sealed class Named
{
    public string Name { get; set; } = "";
}

file sealed class Fielded
{
    public int? Count;
}

file sealed class Cased
{
    [JsonPropertyName("SIZE")]
    public int Loud { get; set; }

    public int Size { get; set; }
}

file sealed class Coded
{
    [RegularExpression("[a-z]+", MatchTimeoutInMilliseconds = 0)]
    public string? Code { get; set; }
}

file sealed class Targets
{
    public List<string> Names { get; set; } = ["a"];
}

file sealed class Trimmed
{
    [StringLength(10)]
    public string? Name { get; set; }
}
