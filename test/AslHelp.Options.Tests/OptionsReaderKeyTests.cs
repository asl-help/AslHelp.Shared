using AslHelp.Options.Errors;
using Json.Schema;
using NUnit.Framework;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace AslHelp.Options.Tests;

[TestFixture]
public class OptionsReaderKeyTests
{
    private const string GuidText = "0f8fad5b-d9cb-469f-a165-70867728950e";

    private static readonly OptionsReaderSettings _bracedGuids = new(new JsonSerializerOptions(OptionsReaderSettings.Default.Json)
    {
        Converters = { new BracedGuidConverter() },
    });

    // Lists key texts for each key type. The reader reads each text as System.Text.Json reads it into a
    // Dictionary<TKey, int> and fails where System.Text.Json fails. The runtime reads the texts of float, double and
    // decimal keys, so a text such as "1e400" can read on 1 framework and fail on another, in both.
    private static readonly (Type KeyType, string[] Texts)[] _keyTexts =
    [
        (typeof(int), ["1", "+1", "01", "-1", "-0", "+0", "007", " 1", "1 ", "1e1", "1.0", ""]),
        (typeof(int), ["2147483647", "2147483648", "-2147483649", "-0000000000000000000001"]),
        (typeof(uint), ["4294967295", "4294967296", "04", "-1", "+4", "-0", "+0"]),
        (typeof(byte), ["255", "256", "-1", "-0", "0000000000000000000001"]),
        (typeof(sbyte), ["-128", "127", "128"]),
        (typeof(short), ["-32768", "32768"]),
        (typeof(ushort), ["65535", "65536"]),
        (typeof(long), ["-9223372036854775808", "9223372036854775808"]),
        (typeof(ulong), ["18446744073709551615", "18446744073709551616"]),
        (typeof(double), ["1", "1.5", "-0", "1e3", "1E+3", ".5", "5.", "NaN", "Infinity", "-Infinity", "1e400", " 1", "1 ", "0x10", "", "1,5", "x"]),
        (typeof(float), ["1.5", "3.4e38", "1e39", "NaN"]),
        (typeof(decimal), ["1.5", "1e2", "79228162514264337593543950335", "79228162514264337593543950336", "NaN", "x"]),
        (typeof(bool), ["true", "false", "True", "FALSE", " true", "1", "", "x"]),
        (typeof(char), ["a", "ab", "", " ", "\u00e9", "\"", "\\"]),
        (typeof(Guid), [GuidText, GuidText.ToUpperInvariant(), "x", ""]),
        (typeof(DateTime), ["2026-11-29", "2026-11-29T10:00", "2026-11-29T10:00:00Z", "2026-11-29T10:00:00.5+01:00", "2026-02-30", "x"]),
        (typeof(DateTimeOffset), ["2026-11-29T10:00:00+01:00", "2026-11-29", "x"]),
        (typeof(TimeSpan), ["01:02:03", "1.01:02:03", "-01:02:03.5", "25:00:00", "x"]),
        (typeof(Version), ["1.2", "1.2.3.4", "1.2.3.4.5", "x"]),
        (typeof(Uri), ["https://example.com/", "relative/path", "a b"]),
        (typeof(Mode), ["Trace", "trace", "DEBUGGAME", "1", "99", "-1", "+1", " 1", "Trace, Debug", "x", ""]),
        (typeof(Sinks), ["Console", "Console, Pipe", "console,file,", "5", "Console, 2", "x"]),
#if NET
        (typeof(DateOnly), ["2026-11-29", "x"]),
        (typeof(TimeOnly), ["10:00", "10:00:00.5", "x"]),
        (typeof(Half), ["1.5", "NaN", "x"]),
        (typeof(Int128), ["1", "+1", "-170141183460469231731687303715884105728", "x"]),
        (typeof(UInt128), ["340282366920938463463374607431768211455", "-1"]),
#endif
    ];

    private static readonly JsonSerializerOptions _plain = new();

    private static readonly OptionsReaderSettings _repeatedKeysRefused = new(new JsonSerializerOptions(OptionsReaderSettings.Default.Json)
    {
        AllowDuplicateProperties = false,
    });

    private static readonly OptionsReaderSettings _snakeEnums = new(new JsonSerializerOptions(OptionsReaderSettings.Default.Json)
    {
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.SnakeCaseLower) },
    });

    /// <summary>
    ///     Gets each key text with its key type.
    /// </summary>
    public static IEnumerable<TestCaseData> KeyTexts
        => _keyTexts.SelectMany(static row => row.Texts.Select(text
            => new TestCaseData(row.KeyType, text).SetArgDisplayNames(row.KeyType.Name, JsonSerializer.Serialize(text))));

    // A key reads as the key that System.Text.Json reads from the same text, and fails where System.Text.Json fails, on
    // every framework.
    [TestCaseSource(nameof(KeyTexts))]
    public void Read_KeyText_MatchesSystemTextJson(Type keyType, string text)
    {
        Assert.That(ReadKey(keyType, text), Is.EqualTo(DeserializeKey(keyType, text)));
    }

    // An integer key also takes a "0x" hex string, which System.Text.Json fails to read.
    [Test]
    public void Read_HexIntegerKey_ReadsWhereSystemTextJsonFails()
    {
        Assert.That((ReadKey(typeof(int), "0x10"), DeserializeKey(typeof(int), "0x10")), Is.EqualTo(((object?)16, (object?)null)));
    }

    // A key that System.Text.Json fails to read is an error with the dictionary, the key and the key type in its message.
    [Test]
    public void Read_DoubleKeyThatDoesNotRead_ReturnsInvalidValue()
    {
        var error = SingleError<KeyHolder<double>>("""{"value":{"x":1}}""");

        Assert.That((error.Kind, error.Path, error.Message), Is.EqualTo((
            OptionsErrorKind.InvalidValue,
            "value.x",
            "'value' has the key \"x\", which isn't a valid double.")));
    }

    // A key outside the pattern of its type fails before System.Text.Json reads it. The schema doesn't take it either.
    [Test]
    public void Read_TimeSpanKeyOutsideThePattern_ReturnsInvalidValue()
    {
        const string Json = """{"value":{"1:02:03":1}}""";

        using (Assert.EnterMultipleScope())
        {
            Assert.That(DeserializeKey(typeof(TimeSpan), "1:02:03"), Is.EqualTo(new TimeSpan(1, 2, 3)));
            Assert.That(SingleError<KeyHolder<TimeSpan>>(Json).Kind, Is.EqualTo(OptionsErrorKind.InvalidValue));
            Assert.That(Accepts(OptionsSchemaExporter.Export<KeyHolder<TimeSpan>>("x"), Json), Is.False);
        }
    }

    // An array key type throws on every framework, as the analyzer reports it.
    [Test]
    public void Read_ArrayKeys_Throws()
    {
        Assert.That(
            () => OptionsReader.Read<KeyHolder<int[]>>("{}", "a.jsonc"),
            Throws.InvalidOperationException.With.Message
                .EqualTo("KeyHolder<int[]>.Value: System.Text.Json doesn't read dictionary keys of type int[]."));
    }

    // A nullable key type throws on every framework.
    [Test]
    public void Read_NullableKeys_Throws()
    {
        Assert.That(
            () => OptionsReader.Read<NullableKeyHolder>("{}", "a.jsonc"),
            Throws.InvalidOperationException.With.Message
                .EqualTo("NullableKeyHolder.Value: System.Text.Json doesn't read dictionary keys of type int?."));
    }

    // 2 texts of 1 key are 1 entry of the dictionary. The last value wins.
    [Test]
    public void Read_DoubleKeyIn2Spellings_TakesTheLast()
    {
        var map = OptionsReader.Read<KeyHolder<double>>("""{"value":{"1":1,"1.0":2,"1e0":3}}""", "a.jsonc").Unwrap().Value;

        Assert.That(map, Is.EqualTo(new Dictionary<double, int> { [1] = 3 }));
    }

    // 2 texts of 1 key in 1 document are a repeated key when AllowDuplicateProperties is off.
    [Test]
    public void Read_DoubleKeyIn2SpellingsWithRepeatedKeysRefused_ReturnsDuplicateKey()
    {
        var error = SingleError<KeyHolder<double>>("""{"value":{"1":1,"1.0":2}}""", _repeatedKeysRefused);

        Assert.That((error.Kind, error.Path), Is.EqualTo((OptionsErrorKind.DuplicateKey, "value[\"1.0\"]")));
    }

    // A later source replaces the entry of an earlier one when both keys read as the same key.
    [Test]
    public void Read_DoubleKeyIn2SpellingsAcrossSources_MergesTheEntries()
    {
        var map = OptionsReader.Read<KeyHolder<double>>(
            OptionsSource.Json("""{"value":{"1":1,"2":2}}""", "base.jsonc"),
            OptionsSource.Json("""{"value":{"1.0":3}}""", "override.jsonc")).Unwrap().Value;

        Assert.That(map, Is.EqualTo(new Dictionary<double, int> { [1] = 3, [2] = 2 }));
    }

    // An object source writes each key as System.Text.Json writes it, so it reads back as the same key.
    [Test]
    public void Read_ObjectSourceWithKeysOfOtherTypes_ReadsThemBack()
    {
        KeyHolder<Guid> guids = new() { Value = { [Guid.Parse(GuidText)] = 1 } };
        KeyHolder<double> doubles = new() { Value = { [1.5] = 2, [-0.25] = 3 } };

        using (Assert.EnterMultipleScope())
        {
            Assert.That(OptionsReader.Read<KeyHolder<Guid>>(OptionsSource.Object(guids, "code")).Unwrap().Value, Is.EqualTo(guids.Value));
            Assert.That(OptionsReader.Read<KeyHolder<double>>(OptionsSource.Object(doubles, "code")).Unwrap().Value, Is.EqualTo(doubles.Value));
        }
    }

    // The rest of a colon key is 1 key of the dictionary, read as its type.
    [Test]
    public void Read_ColonKeyIntoAGuidDictionary_ReadsTheKey()
    {
        string json = $$"""{"value:{{GuidText}}":1}""";

        using (Assert.EnterMultipleScope())
        {
            Assert.That(OptionsReader.Read<KeyHolder<Guid>>(json, "a.jsonc").Unwrap().Value[Guid.Parse(GuidText)], Is.EqualTo(1));
            Assert.That(Accepts(OptionsSchemaExporter.Export<KeyHolder<Guid>>("x"), json), Is.True);
            Assert.That(Accepts(OptionsSchemaExporter.Export<KeyHolder<Guid>>("x"), """{"value:x":1}"""), Is.False);
        }
    }

    // A flags enum key takes a list of members in 1 string, such as "console, pipe". The schema takes it too.
    [Test]
    public void Read_FlagsKeyWithNamesJoinedByCommas_ReadsTheCombination()
    {
        const string Json = """{"value":{"console, pipe":1}}""";

        using (Assert.EnterMultipleScope())
        {
            Assert.That(OptionsReader.Read<KeyHolder<Sinks>>(Json, "a.jsonc").Unwrap().Value[Sinks.Console | Sinks.Pipe], Is.EqualTo(1));
            Assert.That(Accepts(OptionsSchemaExporter.Export<KeyHolder<Sinks>>("x"), Json), Is.True);
        }
    }

    // An enum key takes a number unless AllowChoiceNumbers is off.
    [Test]
    public void Read_EnumKeyNumber_FollowsAllowChoiceNumbers()
    {
        const string Json = """{"value":{"3":1}}""";
        OptionsReaderSettings withoutNumbers = new() { AllowChoiceNumbers = false };

        using (Assert.EnterMultipleScope())
        {
            Assert.That(OptionsReader.Read<KeyHolder<Mode>>(Json, "a.jsonc").Unwrap().Value[Mode.DebugGame], Is.EqualTo(1));
            Assert.That(Accepts(OptionsSchemaExporter.Export<KeyHolder<Mode>>("x"), Json), Is.True);
            Assert.That(SingleError<KeyHolder<Mode>>(Json, withoutNumbers).Kind, Is.EqualTo(OptionsErrorKind.UnknownChoice));
        }
    }

    // The schema takes an integer key with a sign or leading zeros, as the reader does.
    [TestCase("+1")]
    [TestCase("007")]
    [TestCase("-0")]
    public void Export_IntegerKeyWithSignOrZeros_SchemaTakesIt(string key)
    {
        Assert.That(Accepts(OptionsSchemaExporter.Export<KeyHolder<int>>("x"), $$$"""{"value":{"{{{key}}}":1}}"""), Is.True);
    }

    // The keys of a type with a pattern follow the pattern. A key of a type without one, such as a double, can be any text,
    // because its text goes to the runtime.
    [Test]
    public void Export_KeysOfOtherTypes_StateThePatternOfTheType()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(
                OptionsSchemaExporter.Export<KeyHolder<Guid>>("x")["properties"]!["value"]!["propertyNames"]!.ToJsonString(),
                Is.EqualTo("""{"pattern":"^(?:[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12})$"}"""));
            Assert.That(
                OptionsSchemaExporter.Export<KeyHolder<double>>("x")["properties"]!["value"]!.AsObject().ContainsKey("propertyNames"),
                Is.False);
        }
    }

    // A converter of the settings reads a key in its own form, so the reader takes what the converter takes. The schema
    // doesn't state the pattern of the type for it.
    [TestCase("{0f8fad5b-d9cb-469f-a165-70867728950e}")]
    [TestCase("0f8fad5bd9cb469fa16570867728950e")]
    [TestCase(GuidText)]
    public void Read_GuidKeyUnderAConverterOfTheSettings_MatchesSystemTextJson(string text)
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(ReadKey(typeof(Guid), text, _bracedGuids), Is.EqualTo(DeserializeKey(typeof(Guid), text, _bracedGuids.Json)));
            Assert.That(Export<Guid>(_bracedGuids).ContainsKey("propertyNames"), Is.False);
        }
    }

    // An enum key under a JsonStringEnumConverter of the settings reads as the converter reads it, with the policy of the
    // converter.
    [TestCase("debug_game")]
    [TestCase("DebugGame")]
    [TestCase("debug-game")]
    [TestCase("info")]
    [TestCase("3")]
    [TestCase("Trace, Debug")]
    [TestCase("x")]
    public void Read_EnumKeyUnderAStringEnumConverter_MatchesSystemTextJson(string text)
    {
        Assert.That(ReadKey(typeof(Mode), text, _snakeEnums), Is.EqualTo(DeserializeKey(typeof(Mode), text, _snakeEnums.Json)));
    }

    // An object source writes a key of a converted enum without the DictionaryKeyPolicy, because the reader reads keys
    // without it. The entry then reads back.
    [Test]
    public void Read_ObjectSourceWithConvertedEnumKeysAndAKeyPolicy_ReadsThemBack()
    {
        OptionsReaderSettings settings = new(new JsonSerializerOptions(_snakeEnums.Json) { DictionaryKeyPolicy = JsonNamingPolicy.KebabCaseUpper });
        KeyHolder<Mode> modes = new() { Value = { [Mode.DebugGame] = 1 } };

        Assert.That(OptionsReader.Read<KeyHolder<Mode>>(settings, OptionsSource.Object(modes, "code")).Unwrap().Value, Is.EqualTo(modes.Value));
    }

    // A key of an object source that System.Text.Json can't write, such as an infinite double, is an error of the source.
    [Test]
    public void Read_ObjectSourceWithAnInfiniteDoubleKey_ReturnsInvalidValue()
    {
        KeyHolder<double> doubles = new() { Value = { [1.5] = 1, [double.NegativeInfinity] = 2 } };

        var error = ((OptionsErrors)OptionsReader.Read<KeyHolder<double>>(OptionsSource.Object(doubles, "code")).UnwrapErr()).Errors.Single();

        Assert.That((error.Kind, error.Path), Is.EqualTo((OptionsErrorKind.InvalidValue, "value")));
    }

    // 2 colon keys of a text source that read as 1 double key are 1 entry. The last value wins.
    [Test]
    public void Read_TextSourceWithADoubleKeyIn2Spellings_TakesTheLast()
    {
        var source = OptionsSource.Text([new("value:1", "1"), new("value:1.0", "2")], "command line");

        var map = OptionsReader.Read<KeyHolder<double>>(source).Unwrap().Value;

        Assert.That(map, Is.EqualTo(new Dictionary<double, int> { [1] = 2 }));
    }

    // An object source writes a flags key that isn't 1 member as the members of its flags. That text reads back when
    // AllowChoiceMemberNames is off.
    [Test]
    public void Read_ObjectSourceWithAFlagsKeyWithoutAName_ReadsItBack()
    {
        OptionsReaderSettings settings = new() { AllowChoiceMemberNames = false };
        KeyHolder<Access> access = new() { Value = { [Access.ReadOnly | Access.Hidden] = 1, [Access.WriteOnly] = 2 } };

        Assert.That(OptionsReader.Read<KeyHolder<Access>>(settings, OptionsSource.Object(access, "code")).Unwrap().Value, Is.EqualTo(access.Value));
    }

    // 2 offsets of 1 instant are 1 key. The entry keeps the first key and takes the last value, as System.Text.Json does.
    [Test]
    public void Read_DateTimeOffsetKeysOfOneInstant_MatchSystemTextJson()
    {
        const string Json = """{"value":{"2026-11-29T10:00:00+01:00":1,"2026-11-29T09:00:00Z":2}}""";

        var read = OptionsReader.Read<KeyHolder<DateTimeOffset>>(Json, "a.jsonc").Unwrap().Value.Single();
        var expected = JsonSerializer.Deserialize<Dictionary<string, Dictionary<DateTimeOffset, int>>>(Json, _plain)!["value"].Single();

        Assert.That((read.Key.Offset, read.Value), Is.EqualTo((expected.Key.Offset, expected.Value)));
    }

    // A key type with a converter that doesn't read keys throws, as System.Text.Json fails to read a key of it.
    [Test]
    public void Read_KeyTypeWithAConverterWithoutKeys_Throws()
    {
        Assert.That(
            () => OptionsReader.Read<KeyHolder<Point>>("{}", "a.jsonc"),
            Throws.InvalidOperationException.With.Message
                .EqualTo("KeyHolder<Point>.Value: System.Text.Json doesn't read dictionary keys of type Point."));
    }

    // A key converter that throws a FormatException for the empty key doesn't stop the read, because System.Text.Json
    // only calls it for a key of the document.
    [Test]
    public void Read_KeyConverterThatThrowsForTheEmptyKey_ReadsTheKeys()
    {
        string json = $$$"""{"value":{"{{{GuidText}}}":1}}""";

        using (Assert.EnterMultipleScope())
        {
            Assert.That(OptionsReader.Read<KeyHolder<Id>>("{}", "a.jsonc").Unwrap().Value, Is.Empty);
            Assert.That(OptionsReader.Read<KeyHolder<Id>>(json, "a.jsonc").Unwrap().Value[new(Guid.Parse(GuidText))], Is.EqualTo(1));
            Assert.That(Accepts(OptionsSchemaExporter.Export<KeyHolder<Id>>("x"), json), Is.True);
        }
    }

    // The number of an enum key past the range of the enum fails. The schema takes it, as the remarks of the exporter list.
    [Test]
    public void Read_EnumKeyNumberPastTheRange_IsAnExceptionOfTheSchema()
    {
        const string Json = """{"value":{"4294967296":1}}""";

        using (Assert.EnterMultipleScope())
        {
            Assert.That(SingleError<KeyHolder<Mode>>(Json).Kind, Is.EqualTo(OptionsErrorKind.UnknownChoice));
            Assert.That(DeserializeKey(typeof(Mode), "4294967296"), Is.Null);
            Assert.That(Accepts(OptionsSchemaExporter.Export<KeyHolder<Mode>>("x"), Json), Is.True);
        }
    }

    // The reader and the schema take the same integer keys.
    [TestCase(typeof(int), "+1")]
    [TestCase(typeof(int), "-0")]
    [TestCase(typeof(int), "+")]
    [TestCase(typeof(int), "-")]
    [TestCase(typeof(int), "+0x10")]
    [TestCase(typeof(int), "-0x10")]
    [TestCase(typeof(int), "1_000")]
    [TestCase(typeof(uint), "+4")]
    [TestCase(typeof(uint), "-0")]
    [TestCase(typeof(uint), "-0x10")]
    [TestCase(typeof(uint), "00")]
    public void Read_IntegerKeys_ReaderAndSchemaAgree(Type keyType, string text)
    {
        var holderType = typeof(KeyHolder<>).MakeGenericType(keyType);
        string json = "{\"value\":{" + JsonSerializer.Serialize(text) + ":1}}";
        var schema = (JsonObject)typeof(OptionsSchemaExporter).GetMethods()
            .Single(static method => method.Name == nameof(OptionsSchemaExporter.Export)
                && method.IsGenericMethodDefinition
                && method.GetParameters().Length == 1)
            .MakeGenericMethod(holderType)
            .Invoke(null, ["x"])!;

        Assert.That(Accepts(schema, json), Is.EqualTo(TypedReader.Read(holderType, json).Errors is null));
    }

    // The schema takes every enum key that the reader takes, in a dictionary and as the rest of a colon key.
    [TestCase(" trace ")]
    [TestCase("trace,")]
    [TestCase("trace,debug")]
    [TestCase(" trace")]
    [TestCase("INFO")]
    [TestCase("DebugGame")]
    [TestCase(" 3 ")]
    [TestCase("+3")]
    public void Export_EnumKeyTheReaderTakes_Validates(string key)
    {
        string nested = "{\"levels\":{" + JsonSerializer.Serialize(key) + ":1}}";
        string colon = "{" + JsonSerializer.Serialize("levels:" + key) + ":1}";
        var schema = OptionsSchemaExporter.Export<Keys>("x");

        using (Assert.EnterMultipleScope())
        {
            Assert.That((OptionsReader.Read<Keys>(nested, "a.jsonc").IsOk, Accepts(schema, nested)), Is.EqualTo((true, true)));
            Assert.That((OptionsReader.Read<Keys>(colon, "a.jsonc").IsOk, Accepts(schema, colon)), Is.EqualTo((true, true)));
        }
    }

    private static object? ReadKey(
        Type keyType,
        string text,
        OptionsReaderSettings? settings = null)
    {
        var holderType = typeof(KeyHolder<>).MakeGenericType(keyType);
        string json = "{\"value\":{" + JsonSerializer.Serialize(text) + ":1}}";
        var (holder, _) = TypedReader.Read(holderType, json, settings ?? OptionsReaderSettings.Default);

        return holder is null ? null : SingleKey((IDictionary)holderType.GetProperty("Value")!.GetValue(holder)!);
    }

    private static object? DeserializeKey(
        Type keyType,
        string text,
        JsonSerializerOptions? options = null)
    {
        try
        {
            var dictionaryType = typeof(Dictionary<,>).MakeGenericType(keyType, typeof(int));
            var map = JsonSerializer.Deserialize("{" + JsonSerializer.Serialize(text) + ":1}", dictionaryType, options ?? _plain);
            return SingleKey((IDictionary)map!);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static object SingleKey(IDictionary map)
    {
        return map.Keys.Cast<object>().Single();
    }

    private static OptionsError SingleError<T>(string json, OptionsReaderSettings? settings = null)
    {
        return ((OptionsErrors)OptionsReader.Read<T>(json, "a.jsonc", settings ?? OptionsReaderSettings.Default).UnwrapErr()).Errors.Single();
    }

    private static JsonObject Export<TKey>(OptionsReaderSettings settings)
        where TKey : notnull
    {
        return OptionsSchemaExporter.Export<KeyHolder<TKey>>("x", settings)["properties"]!["value"]!.AsObject();
    }

    private static bool Accepts(JsonObject schema, string json)
    {
        using var document = JsonDocument.Parse(json);
        return JsonSchema.FromText(schema.ToJsonString()).Evaluate(document.RootElement, new EvaluationOptions()).IsValid;
    }
}

file sealed class KeyHolder<TKey>
    where TKey : notnull
{
    public Dictionary<TKey, int> Value { get; set; } = [];
}

file sealed class NullableKeyHolder
{
    // Declares the key type on purpose, because the test checks that the reader throws for it.
#pragma warning disable CS8714
    public Dictionary<int?, int> Value { get; set; } = [];
#pragma warning restore CS8714
}

// Reads and writes a Guid in braces, also as a key.
file sealed class BracedGuidConverter : JsonConverter<Guid>
{
    public override Guid Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        return Parse(reader.GetString()!);
    }

    public override Guid ReadAsPropertyName(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        return Parse(reader.GetString()!);
    }

    public override void Write(Utf8JsonWriter writer, Guid value, JsonSerializerOptions options)
    {
        writer.WriteStringValue(value.ToString("B"));
    }

    public override void WriteAsPropertyName(Utf8JsonWriter writer, Guid value, JsonSerializerOptions options)
    {
        writer.WritePropertyName(value.ToString("B"));
    }

    private static Guid Parse(string text)
    {
        return Guid.TryParseExact(text, "B", out var guid) ? guid : throw new JsonException();
    }
}

[JsonConverter(typeof(IdConverter))]
file readonly record struct Id(
    Guid Value);

// Reads and writes an id as its Guid, also as a key. Guid.Parse throws a FormatException for text that isn't a Guid.
file sealed class IdConverter : JsonConverter<Id>
{
    public override Id Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        return new(Guid.Parse(reader.GetString()!));
    }

    public override Id ReadAsPropertyName(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        return new(Guid.Parse(reader.GetString()!));
    }

    public override void Write(Utf8JsonWriter writer, Id value, JsonSerializerOptions options)
    {
        writer.WriteStringValue(value.Value);
    }

    public override void WriteAsPropertyName(Utf8JsonWriter writer, Id value, JsonSerializerOptions options)
    {
        writer.WritePropertyName(value.Value.ToString());
    }
}

[Flags]
file enum Access
{
    None = 0,

    ReadOnly = 1,

    WriteOnly = 2,

    Hidden = 4,
}

[JsonConverter(typeof(PointConverter))]
file readonly record struct Point(
    int X,
    int Y);

// Reads and writes a point as an array of 2 numbers, without a form for keys.
file sealed class PointConverter : JsonConverter<Point>
{
    public override Point Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        var numbers = JsonSerializer.Deserialize<int[]>(ref reader, options)!;
        return new(numbers[0], numbers[1]);
    }

    public override void Write(Utf8JsonWriter writer, Point value, JsonSerializerOptions options)
    {
        JsonSerializer.Serialize(writer, new[] { value.X, value.Y }, options);
    }
}
