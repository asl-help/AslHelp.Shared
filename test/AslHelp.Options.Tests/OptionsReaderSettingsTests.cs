using AslHelp.Options.Contracts;
using AslHelp.Options.Errors;
using Json.Schema;
using NUnit.Framework;
using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace AslHelp.Options.Tests;

[TestFixture]
public class OptionsReaderSettingsTests
{
    private static readonly OptionsReaderSettings _pointSettings = new(PointJson());

    private static readonly ReferenceHandler[] _referenceHandlers = [ReferenceHandler.Preserve, ReferenceHandler.IgnoreCycles];

    // The preset matches camel case keys exactly and reads JSONC.
    [Test]
    public void Default_Json_HasStrictCamelCaseJsoncOptions()
    {
        var settings = OptionsReaderSettings.Default;
        var json = settings.Json;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(json.IsReadOnly, Is.True);
            Assert.That(json.PropertyNamingPolicy, Is.SameAs(JsonNamingPolicy.CamelCase));
            Assert.That(json.UnmappedMemberHandling, Is.EqualTo(JsonUnmappedMemberHandling.Disallow));
            Assert.That(json.AllowDuplicateProperties, Is.False);
            Assert.That(json.RespectNullableAnnotations, Is.True);
            Assert.That(json.RespectRequiredConstructorParameters, Is.True);
            Assert.That(json.ReadCommentHandling, Is.EqualTo(JsonCommentHandling.Skip));
            Assert.That(json.AllowTrailingCommas, Is.True);
            Assert.That(settings.RegexMatchTimeout, Is.EqualTo(TimeSpan.FromSeconds(2)));
        }
    }

    // A new instance copies the preset but doesn't share the instance or its options.
    [Test]
    public void Constructor_NoArguments_HasTheValuesOfDefault()
    {
        OptionsReaderSettings settings = new();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(settings, Is.Not.SameAs(OptionsReaderSettings.Default));
            Assert.That(settings.Json, Is.Not.SameAs(OptionsReaderSettings.Default.Json));
            Assert.That(Describe(settings.Json), Is.EqualTo(Describe(OptionsReaderSettings.Default.Json)));
            Assert.That(settings.RegexMatchTimeout, Is.EqualTo(OptionsReaderSettings.Default.RegexMatchTimeout));
        }
    }

    // The settings copy the caller's options, so a later change of the caller's instance doesn't reach them.
    [Test]
    public void Constructor_Json_CopiesTheCallersOptions()
    {
        JsonSerializerOptions json = new() { Converters = { new PointConverter() } };
        OptionsReaderSettings settings = new(json);

        json.Converters.Add(new JsonStringEnumConverter());

        using (Assert.EnterMultipleScope())
        {
            Assert.That(json.IsReadOnly, Is.False);
            Assert.That(json.TypeInfoResolver, Is.Null);
            Assert.That(json.Converters, Has.Count.EqualTo(2));
            Assert.That(settings.Json, Is.Not.SameAs(json));
            Assert.That(settings.Json.Converters.Select(static converter => converter.GetType()), Is.EqualTo([typeof(PointConverter)]));
        }
    }

    // The copy is read-only, so nothing changes it after a contract is built from it.
    [Test]
    public void Json_Changed_Throws()
    {
        OptionsReaderSettings settings = new();

        Assert.That(() => settings.Json.AllowTrailingCommas = false, Throws.InvalidOperationException);
    }

    // The checker doesn't read $id and $ref metadata, so a reference handler is refused.
    [TestCaseSource(nameof(_referenceHandlers))]
    public void Constructor_ReferenceHandler_Throws(ReferenceHandler handler)
    {
        JsonSerializerOptions json = new() { ReferenceHandler = handler };

        Assert.That(
            () => new OptionsReaderSettings(json),
            Throws.ArgumentException.With.Property(nameof(ArgumentException.ParamName)).EqualTo("json")
                .And.Message.StartsWith(SR.SettingsReferenceHandler));
    }

    // The checker reads numbers strictly, so options that read numbers from strings or write them as strings are refused.
    [TestCase(JsonNumberHandling.AllowReadingFromString)]
    [TestCase(JsonNumberHandling.WriteAsString)]
    [TestCase(JsonNumberHandling.AllowNamedFloatingPointLiterals)]
    public void Constructor_LooseNumberHandling_Throws(JsonNumberHandling handling)
    {
        JsonSerializerOptions json = new() { NumberHandling = handling };

        Assert.That(
            () => new OptionsReaderSettings(json),
            Throws.ArgumentException.With.Property(nameof(ArgumentException.ParamName)).EqualTo("json")
                .And.Message.StartsWith(SR.FormatSettingsNumberHandling(handling)));
    }

    // The web preset reads numbers from strings, so it's refused too.
    [Test]
    public void Constructor_WebOptions_Throws()
    {
        Assert.That(() => new OptionsReaderSettings(JsonSerializerOptions.Web), Throws.ArgumentException);
    }

    // A converter of the settings reads its type as a whole value, while the preset reads the same type as a section.
    [Test]
    public void Read_ConverterOfTheSettings_BindsThroughIt()
    {
        const string Json = """{"origin":"1,2"}""";

        var drawing = OptionsReader.Read<Drawing>(Json, "a.jsonc", _pointSettings).Unwrap();
        var error = ((OptionsErrors)OptionsReader.Read<Drawing>(Json, "a.jsonc").UnwrapErr()).Errors.Single();

        using (Assert.EnterMultipleScope())
        {
            Assert.That((drawing.Origin!.X, drawing.Origin.Y), Is.EqualTo((1, 2)));
            Assert.That((error.Kind, error.Path), Is.EqualTo((OptionsErrorKind.TypeMismatch, "origin")));
        }
    }

    // A JsonException of the caller's converter is an error of the document at the value, not an exception.
    [Test]
    public void Read_ConverterOfTheSettingsRefusesAValue_ReturnsInvalidValueAtItsPosition()
    {
        var error = ((OptionsErrors)OptionsReader.Read<Drawing>("""{"origin":"x"}""", "a.jsonc", _pointSettings).UnwrapErr()).Errors.Single();

        using (Assert.EnterMultipleScope())
        {
            Assert.That((error.Kind, error.Path, error.Line, error.Column), Is.EqualTo((OptionsErrorKind.InvalidValue, "origin", 1, 11)));
            Assert.That(error.Message, Does.Contain(PointConverter.Refusal));
        }
    }

    // Each part of a read of several types binds through the type info of the settings.
    [Test]
    public void Read_SeveralTypesWithSettings_BindsEachPartThroughItsConverter()
    {
        var values = OptionsReader.Read(
            _pointSettings,
            [typeof(Drawing), typeof(Marker)],
            OptionsSource.Json("""{"origin":"1,2","at":"3,4"}""", "a.jsonc")).Unwrap();

        var drawing = (Drawing)values[0];
        var marker = (Marker)values[1];

        Assert.That((drawing.Origin!.X, drawing.Origin.Y, marker.At!.X, marker.At.Y), Is.EqualTo((1, 2, 3, 4)));
    }

    // An untyped member of an object source is written through the converter of the settings, not as a section.
    [Test]
    public void Read_ObjectSourceWithSettings_WritesUntypedValuesThroughTheConverter()
    {
        Sketch instance = new() { Shape = new Point { X = 1, Y = 2 } };

        var withConverter = OptionsReader.Read<Sketch>(_pointSettings, OptionsSource.Object(instance, "code")).Unwrap();
        var without = OptionsReader.Read<Sketch>(OptionsSource.Object(instance, "code")).Unwrap();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(((JsonElement)withConverter.Shape!).GetString(), Is.EqualTo("1,2"));
            Assert.That(((JsonElement)without.Shape!).ValueKind, Is.EqualTo(JsonValueKind.Object));
        }
    }

    // A validation attribute gets the list the caller's converter reads, so it checks Point values.
    [Test]
    public void Read_ValidationAttributeWithSettings_GetsTheValueTheConverterReads()
    {
        var route = OptionsReader.Read<Route>("""{"points":["1,2","3,4"]}""", "a.jsonc", _pointSettings).Unwrap();
        var error = ((OptionsErrors)OptionsReader.Read<Route>("""{"points":["1,2","0,0"]}""", "a.jsonc", _pointSettings).UnwrapErr())
            .Errors.Single();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(route.Points!.Select(static point => (point.X, point.Y)), Is.EqualTo([(1, 2), (3, 4)]));
            Assert.That(
                (error.Kind, error.Path, error.Message),
                Is.EqualTo((OptionsErrorKind.InvalidValue, "points", NonZeroPointsAttribute.Refusal)));
        }
    }

    // A converter decides the form of its value, so the schema takes any value for the member.
    [Test]
    public void Export_ConverterOfTheSettings_ExportsTheMemberAsAnyValue()
    {
        var withConverter = OptionsSchemaExporter.Export<Drawing>("Drawing", _pointSettings);
        var without = OptionsSchemaExporter.Export<Drawing>("Drawing");
        using var document = JsonDocument.Parse("""{"origin":"1,2"}""");

        bool isValid = JsonSchema.FromText(withConverter.ToJsonString()).Evaluate(document.RootElement, new EvaluationOptions()).IsValid;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(withConverter["properties"]!["origin"]!.ToJsonString(), Is.EqualTo("{}"));
            Assert.That(without["properties"]!["origin"]!.ToJsonString(), Does.Contain("$ref"));
            Assert.That(isValid, Is.True);
        }
    }

    // The timeout of the settings reaches a plain attribute only on .NET Framework, where the attribute starts at 0.
    [Test]
    public void Get_RegexMatchTimeout_AppliesOnlyWithoutATimeoutOnTheMember()
    {
        OptionsReaderSettings settings = new() { RegexMatchTimeout = TimeSpan.FromMilliseconds(250) };
        var root = (ObjectContract)RootContract.Get(typeof(Patterns), settings).Root;

        TimeSpan timeoutOf(string key)
        {
            return root.TryGetMember(key, out var member) ? member.ItemRules.OfType<PatternRule>().Single().Regex.MatchTimeout : default;
        }

        using (Assert.EnterMultipleScope())
        {
            Assert.That(timeoutOf("fallback"), Is.EqualTo(TimeSpan.FromMilliseconds(250)));
            Assert.That(timeoutOf("own"), Is.EqualTo(TimeSpan.FromMilliseconds(50)));
            Assert.That(timeoutOf("infinite"), Is.EqualTo(Regex.InfiniteMatchTimeout));
#if NETFRAMEWORK
            Assert.That(timeoutOf("plain"), Is.EqualTo(TimeSpan.FromMilliseconds(250)));
#else
            Assert.That(timeoutOf("plain"), Is.EqualTo(TimeSpan.FromSeconds(2)));
#endif
        }
    }

    // A pattern that backtracks fails after the timeout of the settings, well before the 2 seconds of the preset.
    [Test]
    public void Read_RegexMatchTimeoutOfTheSettings_ReportsPatternTimeout()
    {
        OptionsReaderSettings settings = new() { RegexMatchTimeout = TimeSpan.FromMilliseconds(50) };
        _ = RootContract.Get(typeof(Slow), settings);

        var stopwatch = Stopwatch.StartNew();
        var result = OptionsReader.Read<Slow>($$"""{"text":"{{new string('x', 40)}}"}""", "a.jsonc", settings);
        stopwatch.Stop();

        var error = ((OptionsErrors)result.UnwrapErr()).Errors.Single();

        using (Assert.EnterMultipleScope())
        {
            Assert.That((error.Kind, error.Path), Is.EqualTo((OptionsErrorKind.PatternTimeout, "text")));
            Assert.That(stopwatch.Elapsed, Is.LessThan(TimeSpan.FromSeconds(1)));
        }
    }

    // The ArgumentOutOfRangeException of Regex for a timeout of 0 reaches the caller, not the error for an invalid pattern.
    [Test]
    public void Read_RegexMatchTimeoutZero_ThrowsArgumentOutOfRange()
    {
        OptionsReaderSettings settings = new() { RegexMatchTimeout = TimeSpan.Zero };

        Assert.That(() => OptionsReader.Read<Slow>("{}", "a.jsonc", settings), Throws.TypeOf<ArgumentOutOfRangeException>());
    }

    // Each settings instance builds and caches contracts of its own.
    [Test]
    public void Get_TwoSettings_BuildAContractEach()
    {
        OptionsReaderSettings first = new();
        OptionsReaderSettings second = new();

        var contract = RootContract.Get(typeof(Drawing), first);
        var names = ChoiceNames.Get(typeof(Mode), first);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(RootContract.Get(typeof(Drawing), first), Is.SameAs(contract));
            Assert.That(RootContract.Get(typeof(Drawing), second), Is.Not.SameAs(contract));
            Assert.That(RootContract.Get(typeof(Drawing), OptionsReaderSettings.Default), Is.Not.SameAs(contract));
            Assert.That(ChoiceNames.Get(typeof(Mode), first), Is.SameAs(names));
            Assert.That(ChoiceNames.Get(typeof(Mode), second), Is.Not.SameAs(names));
            Assert.That(ChoiceNames.Get(typeof(Mode), OptionsReaderSettings.Default), Is.Not.SameAs(names));
        }
    }

    // Reads through settings with and without the converter keep their own outcome in either order.
    [TestCase(true)]
    [TestCase(false)]
    public void Read_TwoSettingsWithDifferentConverters_EachKeepsItsOwnContract(bool converterFirst)
    {
        const string Json = """{"origin":"1,2"}""";

        OptionsReaderSettings withConverter = new(PointJson());
        OptionsReaderSettings without = new();

        bool readsWithConverter;
        bool readsWithout;

        if (converterFirst)
        {
            readsWithConverter = OptionsReader.Read<Drawing>(Json, "a.jsonc", withConverter).IsOk;
            readsWithout = OptionsReader.Read<Drawing>(Json, "a.jsonc", without).IsOk;
        }
        else
        {
            readsWithout = OptionsReader.Read<Drawing>(Json, "a.jsonc", without).IsOk;
            readsWithConverter = OptionsReader.Read<Drawing>(Json, "a.jsonc", withConverter).IsOk;
        }

        Assert.That((readsWithConverter, readsWithout), Is.EqualTo((true, false)));
    }

    // Settings with the values of the preset read like the overloads without settings, for every form of the read.
    [Test]
    public void Read_EveryOverloadWithNewSettings_MatchesTheOverloadWithout()
    {
        const string Bad = """{"origin":{"x":"a"},"zz":1}""";
        const string Good = """{"origin":{"x":1,"y":2}}""";

        OptionsReaderSettings settings = new();
        Type[] types = [typeof(Drawing), typeof(Marker)];
        byte[] badUtf8 = Encoding.UTF8.GetBytes(Bad);
        using var bad = JsonDocument.Parse(Bad);
        using var good = JsonDocument.Parse(Good);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(Message(OptionsReader.Read<Drawing>(Bad, "a", settings)), Is.EqualTo(Message(OptionsReader.Read<Drawing>(Bad, "a"))));
            Assert.That(Message(OptionsReader.Read<Drawing>(badUtf8, "a", settings)), Is.EqualTo(Message(OptionsReader.Read<Drawing>(badUtf8, "a"))));
            Assert.That(
                Message(OptionsReader.Read<Drawing>(bad.RootElement, "a", settings)),
                Is.EqualTo(Message(OptionsReader.Read<Drawing>(bad.RootElement, "a"))));
            Assert.That(
                Message(OptionsReader.Read<Drawing>(settings, OptionsSource.Json(Good, "a"), OptionsSource.Json(Bad, "b"))),
                Is.EqualTo(Message(OptionsReader.Read<Drawing>(OptionsSource.Json(Good, "a"), OptionsSource.Json(Bad, "b")))));
            Assert.That(
                Message(OptionsReader.Read(settings, types, OptionsSource.Json(Bad, "a"))),
                Is.EqualTo(Message(OptionsReader.Read(types, OptionsSource.Json(Bad, "a")))));

            Assert.That(OptionsReader.Read<Drawing>(Good, "a", settings).Unwrap().Origin!.Y, Is.EqualTo(2));
            Assert.That(OptionsReader.Read<Drawing>(Encoding.UTF8.GetBytes(Good), "a", settings).Unwrap().Origin!.Y, Is.EqualTo(2));
            Assert.That(OptionsReader.Read<Drawing>(good.RootElement, "a", settings).Unwrap().Origin!.Y, Is.EqualTo(2));
            Assert.That(OptionsReader.Read<Drawing>(settings, OptionsSource.Json(Good, "a")).Unwrap().Origin!.Y, Is.EqualTo(2));
            Assert.That(((Drawing)OptionsReader.Read(settings, types, OptionsSource.Json(Good, "a")).Unwrap()[0]).Origin!.Y, Is.EqualTo(2));
        }
    }

    // Settings with the values of the preset export the schema the overloads without settings export.
    [Test]
    public void Export_BothOverloadsWithNewSettings_MatchTheOverloadsWithout()
    {
        Type[] types = [typeof(Drawing), typeof(Marker)];

        using (Assert.EnterMultipleScope())
        {
            Assert.That(
                JsonNode.DeepEquals(OptionsSchemaExporter.Export<Widget>("Widget", new()), OptionsSchemaExporter.Export<Widget>("Widget")),
                Is.True);
            Assert.That(
                JsonNode.DeepEquals(OptionsSchemaExporter.Export(types, "Parts", new()), OptionsSchemaExporter.Export(types, "Parts")),
                Is.True);
        }
    }

    private static JsonSerializerOptions PointJson()
    {
        return new(OptionsReaderSettings.Default.Json) { Converters = { new PointConverter() } };
    }

    private static string Message<T>(Result<T> result)
    {
        return result.UnwrapErr().Message;
    }

    private static object Describe(JsonSerializerOptions json)
    {
        return new
        {
            json.AllowDuplicateProperties,
            json.AllowTrailingCommas,
            json.IsReadOnly,
            json.MaxDepth,
            json.NumberHandling,
            json.PropertyNameCaseInsensitive,
            json.PropertyNamingPolicy,
            json.ReadCommentHandling,
            json.RespectNullableAnnotations,
            json.RespectRequiredConstructorParameters,
            json.UnmappedMemberHandling,
            Converters = json.Converters.Count,
        };
    }
}

file sealed class Point
{
    public int X { get; set; }

    public int Y { get; set; }
}

file sealed class PointConverter : JsonConverter<Point>
{
    public const string Refusal = "A point is 2 whole numbers split by a comma.";

    public override Point Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        string[] parts = reader.TokenType == JsonTokenType.String ? reader.GetString()!.Split(',') : [];

        return parts.Length == 2
            && int.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out int x)
            && int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int y)
            ? new Point { X = x, Y = y }
            : throw new JsonException(Refusal);
    }

    public override void Write(Utf8JsonWriter writer, Point value, JsonSerializerOptions options)
    {
        writer.WriteStringValue(FormattableString.Invariant($"{value.X},{value.Y}"));
    }
}

file sealed class NonZeroPointsAttribute : ValidationAttribute
{
    public const string Refusal = "'points' can't have the point 0,0.";

    protected override ValidationResult? IsValid(object? value, ValidationContext validationContext)
    {
        return value is List<Point> points && points.TrueForAll(static point => point.X != 0 || point.Y != 0)
            ? ValidationResult.Success
            : new ValidationResult(Refusal);
    }
}

file sealed class Drawing
{
    public Point? Origin { get; set; }
}

file sealed class Marker
{
    public Point? At { get; set; }
}

file sealed class Sketch
{
    public object? Shape { get; set; }
}

file sealed class Route
{
    [NonZeroPoints]
    public List<Point>? Points { get; set; }
}

file sealed class Patterns
{
    [RegularExpression("a+", MatchTimeoutInMilliseconds = 0)]
    public string? Fallback { get; set; }

    [RegularExpression("a+", MatchTimeoutInMilliseconds = -1)]
    public string? Infinite { get; set; }

    [RegularExpression("a+", MatchTimeoutInMilliseconds = 50)]
    public string? Own { get; set; }

    [RegularExpression("a+")]
    public string? Plain { get; set; }
}

file sealed class Slow
{
    [RegularExpression("(x+x+)+y", MatchTimeoutInMilliseconds = 0)]
    public string? Text { get; set; }
}
