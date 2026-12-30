using AslHelp.Options.Errors;
using NUnit.Framework;
using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace AslHelp.Options.Tests;

[TestFixture]
public class OptionsReaderValidationTests
{
    // An attribute also runs for `null`, as in `Validator`.
    [Test]
    public void Read_NullForAMemberWithAnAttribute_RunsTheAttribute()
    {
        var error = SingleError<NullRefused>("""{"name":null}""");

        Assert.That((error.Kind, error.Path, error.Message), Is.EqualTo((OptionsErrorKind.InvalidValue, "name", "'name' can't be null.")));
    }

    // An attribute only runs on a value without errors, so there's only 1 error.
    [Test]
    public void Read_NullForANonNullableMemberWithAnAttribute_IsNullNotAllowedOnly()
    {
        var error = SingleError<NullRefused>("""{"name":"a","count":null}""");

        Assert.That((error.Kind, error.Path), Is.EqualTo((OptionsErrorKind.NullNotAllowed, "count")));
    }

    [Test]
    public void Read_ClassAttributeOnASection_ReportsTheSection()
    {
        var error = SingleError<HoldsBounds>("""{"bounds":{"min":5,"max":1}}""");

        Assert.That(
            (error.Kind, error.Path, error.Message, error.Line, error.Column),
            Is.EqualTo((OptionsErrorKind.InvalidValue, "bounds", "'bounds' needs min at most max.", 1, 11)));
    }

    [Test]
    public void Read_ClassAttributeOnTheRoot_ReportsTheDocument()
    {
        var error = SingleError<Bounds>("""{"min":5,"max":1}""");

        Assert.That((error.Kind, error.Path, error.Message), Is.EqualTo((OptionsErrorKind.InvalidValue, "", "The document needs min at most max.")));
    }

    [Test]
    public void Read_ClassAttributePasses_Binds()
    {
        var holder = OptionsReader.Read<HoldsBounds>("""{"bounds":{"min":1,"max":5}}""", "a.jsonc").Unwrap();

        Assert.That((holder.Bounds!.Min, holder.Bounds.Max), Is.EqualTo((1, 5)));
    }

    // A section with an error isn't bound, so its rules don't run.
    [Test]
    public void Read_SectionWithAnError_SkipsTheClassAttribute()
    {
        var error = SingleError<HoldsBounds>("""{"bounds":{"min":"x","max":1}}""");

        Assert.That((error.Kind, error.Path), Is.EqualTo((OptionsErrorKind.InvalidNumber, "bounds.min")));
    }

    // The error is at the value of the member that `Validate` names.
    [Test]
    public void Read_ValidatableObjectWithAMemberName_ReportsTheKey()
    {
        var error = SingleError<Span>("""{"start":5,"endTime":1}""");

        Assert.That(
            (error.Kind, error.Path, error.Message, error.Line, error.Column),
            Is.EqualTo((OptionsErrorKind.InvalidValue, "endTime", "EndTime is before Start.", 1, 22)));
    }

    [Test]
    public void Read_ValidatableObjectUnderSnakeCase_ReportsTheKeyOfThePolicy()
    {
        var error = SingleError<Span>("""{"start":5,"end_time":1}""", OptionsProfiles.Snake.Settings);

        Assert.That(error.Path, Is.EqualTo("end_time"));
    }

    // The error is at the section when `Validate` names an unknown member or no member.
    [TestCase("""{"items":[{"start":1,"endTime":2},{"start":0,"endTime":0}]}""", "items[1]")]
    [TestCase("""{"items":[{"start":-1,"endTime":2}]}""", "items[0]")]
    public void Read_ValidatableObjectWithoutAKnownMember_ReportsTheSection(string json, string path)
    {
        var error = SingleError<Spans>(json);

        Assert.That((error.Kind, error.Path), Is.EqualTo((OptionsErrorKind.InvalidValue, path)));
    }

    [Test]
    public void Read_ClassAttributeAndValidatableObject_RunsBoth()
    {
        var errors = ((OptionsErrors)OptionsReader.Read<CheckedTwice>("""{"min":5,"max":1}""", "a.jsonc").UnwrapErr()).Errors;

        Assert.That(errors.Select(static error => error.Message), Is.EqualTo(["The document needs min at most max.", "Max is too small."]));
    }

    [TestCase("""{"min":5}""", """{"max":1}""", false)]
    [TestCase("""{"min":1}""", """{"max":5}""", true)]
    public void Layers_ClassAttribute_ChecksTheMergedSection(string baseJson, string overrideJson, bool passes)
    {
        var result = OptionsReader.Read<Bounds>(OptionsSource.Json(baseJson, "base"), OptionsSource.Json(overrideJson, "override"));

        Assert.That(result.IsOk, Is.EqualTo(passes));
    }

    [Test]
    public void Read_RepeatedSection_ChecksTheReplacedOccurrence()
    {
        var error = SingleError<HoldsBounds>("""{"bounds":{"min":5,"max":1},"bounds":{"min":1,"max":5}}""");

        Assert.That((error.Path, error.Line, error.Column), Is.EqualTo(("bounds", 1, 11)));
    }

    // A getter-only section keeps the values of its initializer, so the rules check those too.
    [Test]
    public void Read_GetterOnlySection_ChecksTheFilledObject()
    {
        var holder = OptionsReader.Read<StartsWithMax>("""{"limits":{"min":5}}""", "a.jsonc").Unwrap();
        var error = SingleError<StartsWithMin>("""{"limits":{"max":5}}""");

        using (Assert.EnterMultipleScope())
        {
            Assert.That((holder.Limits.Min, holder.Limits.Max), Is.EqualTo((5, 10)));
            Assert.That((error.Path, error.Message), Is.EqualTo(("limits", "'limits' needs min at most max.")));
        }
    }

    // A populated section keeps the values of its initializer, so the rules check those too.
    [Test]
    public void Read_PopulatedSection_ChecksTheFilledObject()
    {
        var holder = OptionsReader.Read<PopulatesMax>("""{"limits":{"min":5}}""", "a.jsonc").Unwrap();

        Assert.That((holder.Limits!.Min, holder.Limits.Max), Is.EqualTo((5, 10)));
    }

    // The root of several types doesn't have a type of its own, so its rules run after the bind and don't have a position.
    [Test]
    public void Read_SeveralTypes_ChecksEachPartWithoutAPosition()
    {
        var result = OptionsReader.Read([typeof(Bounds), typeof(Named)], OptionsSource.Json("""{"min":5,"max":1,"name":"a"}""", "a.jsonc"));
        var error = ((OptionsErrors)result.UnwrapErr()).Errors.Single();

        Assert.That(
            (error.Kind, error.Path, error.Message, error.Origin, error.Line),
            Is.EqualTo((OptionsErrorKind.InvalidValue, "", "The document needs min at most max.", "a.jsonc", (int?)null)));
    }

    [Test]
    public void Read_SeveralTypesWithABindError_KeepsTheErrorsBefore()
    {
        var result = OptionsReader.Read(
            new OptionsReaderSettings(),
            [typeof(Bounds), typeof(SecondTime)],
            OptionsSource.Json("""{"min":5,"max":1,"value":"x"}""", "a.jsonc"));

        Assert.That(
            ((OptionsErrors)result.UnwrapErr()).Errors.Select(static error => (error.Path, error.Message)),
            Is.EqualTo([("", "The document needs min at most max."), ("value", "failed the second time")]));
    }

    [Test]
    public void Read_RequiredAnyOfTwice_RequiresEachGroup()
    {
        var error = SingleError<AnyOfTwice>("""{"a":1}""");

        Assert.That((error.Kind, error.Message), Is.EqualTo((OptionsErrorKind.MissingRequired, "The document requires one of c, d.")));
    }

    [Test]
    public void Read_RequiredAnyOfWithOneMember_RequiresIt()
    {
        var error = SingleError<AnyOfOne>("{}");

        Assert.That(error.Message, Is.EqualTo("The document requires one of hash."));
    }

    [Test]
    public void Read_RequiredAnyOfWithARepeat_ListsTheMemberOnce()
    {
        var error = SingleError<AnyOfRepeat>("{}");

        Assert.That(error.Message, Is.EqualTo("The document requires one of a, b."));
    }

    [Test]
    public void Read_RequiredAnyOfWithoutMembers_Binds()
    {
        Assert.That(OptionsReader.Read<AnyOfEmpty>("{}", "a.jsonc").IsOk, Is.True);
    }

    // A group without members isn't in the schema, because an empty `anyOf` isn't valid.
    [Test]
    public void Export_RequiredAnyOfGroups_WritesAnAnyOfPerGroup()
    {
        var twice = OptionsSchemaExporter.Export<AnyOfTwice>("x");
        var empty = OptionsSchemaExporter.Export<AnyOfEmpty>("x");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(CountAnyOf(twice), Is.EqualTo(2));
            Assert.That(CountAnyOf(empty), Is.Zero);
        }
    }

    [Test]
    public void Read_RequiredWhenWithARepeatedValue_ListsTheValueOnce()
    {
        var error = SingleError<WhenRepeated>("""{"kind":"file"}""");

        Assert.That(error.Message, Is.EqualTo("'path' is required when 'kind' is \"file\"."));
    }

    // The rules of a section read its values again, so a converter with its own state can throw there.
    [Test]
    public void Read_ConverterThatThrowsWhileTheClassAttributeBinds_ReturnsTheBindError()
    {
        var error = SingleError<HoldsSecondTimeBounds>("""{"bounds":{"min":1,"max":2,"value":"x"}}""");

        Assert.That(
            (error.Kind, error.Path, error.Message, error.Line, error.Column),
            Is.EqualTo((OptionsErrorKind.InvalidValue, "bounds.value", "failed the second time", 1, 36)));
    }

    // An attribute on a section reads its values again, so a converter with its own state can throw there.
    [Test]
    public void Read_ConverterThatThrowsWhileAMemberAttributeBinds_ReturnsTheBindError()
    {
        var error = SingleError<HoldsCheckedSecondTime>("""{"inner":{"value":"x"}}""");

        Assert.That(
            (error.Kind, error.Path, error.Message, error.Line, error.Column),
            Is.EqualTo((OptionsErrorKind.InvalidValue, "inner.value", "failed the second time", 1, 10)));
    }

    // The read fails, even though the final bind would succeed.
    [Test]
    public void Read_ConverterThatThrowsOnlyWhileTheClassAttributeBinds_ReturnsTheBindError()
    {
        var error = SingleError<HoldsOnceFailingBounds>("""{"bounds":{"min":5,"max":1,"value":"x"}}""");

        Assert.That((error.Path, error.Message), Is.EqualTo(("bounds.value", "failed once")));
    }

    [Test]
    public void Read_ConverterThatThrowsWhileTheClassAttributeBindsAndAnotherError_ReturnsBoth()
    {
        var result = OptionsReader.Read<HoldsSecondTimeBounds>("""{"bounds":{"min":1,"max":2,"value":"x"},"unknown":1}""", "a.jsonc");

        Assert.That(
            ((OptionsErrors)result.UnwrapErr()).Errors.Select(static error => error.Path),
            Is.EquivalentTo(["bounds.value", "unknown"]));
    }

    [Test]
    public void Read_ConverterThatThrowsWhileAPopulatedSectionFills_ReturnsTheBindError()
    {
        var error = SingleError<HoldsPopulatedSecondTimeBounds>("""{"bounds":{"min":1,"value":"x"}}""");

        Assert.That((error.Path, error.Message), Is.EqualTo(("bounds.value", "failed the second time")));
    }

    // A result of `Validate` for a part has the key of its member, but not a position.
    [Test]
    public void Read_SeveralTypesWithAValidateResultForAMember_ReportsTheKey()
    {
        var result = OptionsReader.Read([typeof(Span), typeof(Named)], OptionsSource.Json("""{"start":5,"endTime":1}""", "a.jsonc"));
        var error = ((OptionsErrors)result.UnwrapErr()).Errors.Single();

        Assert.That((error.Path, error.Message, error.Line), Is.EqualTo(("endTime", "EndTime is before Start.", (int?)null)));
    }

    // The document doesn't set the member, so the position is the position of the section.
    [Test]
    public void Read_ValidateResultForAnAbsentMember_ReportsTheKeyAtTheSection()
    {
        var error = SingleError<Spans>("""{"items":[{"start":5}]}""");

        Assert.That((error.Path, error.Message, error.Line, error.Column), Is.EqualTo(("items[0].endTime", "EndTime is before Start.", 1, 11)));
    }

    [Test]
    public void Read_ClassAttributeOnADictionaryValueOrAStruct_ReportsTheValue()
    {
        var map = SingleError<MapsBounds>("""{"map":{"a":{"min":5,"max":1}}}""");
        var value = SingleError<HoldsBoundsValue>("""{"bounds":{"min":5,"max":1}}""");

        using (Assert.EnterMultipleScope())
        {
            Assert.That((map.Path, map.Message, map.Line, map.Column), Is.EqualTo(("map.a", "'map.a' needs min at most max.", 1, 13)));
            Assert.That((value.Path, value.Message), Is.EqualTo(("bounds", "'bounds' needs min at most max.")));
        }
    }

    [Test]
    public void Read_InheritedAndOwnRequiredAnyOf_RequiresEachGroup()
    {
        var errors = ((OptionsErrors)OptionsReader.Read<AnyOfDerived>("{}", "a.jsonc").UnwrapErr()).Errors;

        Assert.That(
            errors.Select(static error => error.Message),
            Is.EquivalentTo(["The document requires one of c.", "The document requires one of a, b."]));
    }

    [Test]
    public void Read_RequiredAnyOfWithNull_Binds()
    {
        Assert.That(OptionsReader.Read<AnyOfNull>("{}", "a.jsonc").IsOk, Is.True);
    }

    [Test]
    public void Read_ValidateResultWithoutAMessage_ReportsAnInvalidValue()
    {
        var error = SingleError<Unexplained>("{}");

        Assert.That((error.Kind, error.Message), Is.EqualTo((OptionsErrorKind.InvalidValue, "The document has a value that its type doesn't take.")));
    }

    [Test]
    public void Export_SeveralTypesWithRequiredAnyOf_WritesAnAnyOfPerGroup()
    {
        var schema = OptionsSchemaExporter.Export([typeof(AnyOfOne), typeof(AnyOfRepeat)], "x");

        Assert.That(CountAnyOf(schema), Is.EqualTo(2));
    }

    private static int CountAnyOf(JsonObject schema)
    {
        return schema["allOf"]?.AsArray().Count(static rule => rule!["anyOf"] is not null) ?? 0;
    }

    private static OptionsError SingleError<T>(
        string json,
        OptionsReaderSettings? settings = null)
    {
        var result = OptionsReader.Read<T>(json, "a.jsonc", settings ?? OptionsReaderSettings.Default);

        return ((OptionsErrors)result.UnwrapErr()).Errors.Single();
    }
}

// Fails for `null`, so a test shows whether the attribute ran.
[AttributeUsage(AttributeTargets.Property)]
file sealed class NotNullValueAttribute : ValidationAttribute
{
    public override bool IsValid(object? value)
    {
        return value is not null;
    }

    public override string FormatErrorMessage(string name)
    {
        return $"{name} can't be null.";
    }
}

[AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct)]
file sealed class MinAtMostMaxAttribute : ValidationAttribute
{
    public override bool IsValid(object? value)
    {
        return value is not IBounds bounds || bounds.Min <= bounds.Max;
    }

    public override string FormatErrorMessage(string name)
    {
        return $"{name} needs min at most max.";
    }
}

file interface IBounds
{
    int Min { get; }

    int Max { get; }
}

file sealed class NullRefused
{
    [NotNullValue]
    public int Count { get; set; }

    [NotNullValue]
    public string? Name { get; set; }
}

[MinAtMostMax]
file sealed class Bounds : IBounds
{
    public int Max { get; set; }

    public int Min { get; set; }
}

file sealed class HoldsBounds
{
    public Bounds? Bounds { get; set; }
}

file sealed class StartsWithMax
{
    public Bounds Limits { get; } = new() { Max = 10 };
}

file sealed class StartsWithMin
{
    public Bounds Limits { get; } = new() { Min = 10 };
}

file sealed class PopulatesMax
{
    [JsonObjectCreationHandling(JsonObjectCreationHandling.Populate)]
    public Bounds? Limits { get; set; } = new() { Max = 10 };
}

file sealed class SecondTime
{
    [JsonConverter(typeof(SecondTimeConverter))]
    public string? Value { get; set; }
}

file sealed class SecondTimeConverter : JsonConverter<string>
{
    private int _reads;

    public override string Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        return ++_reads == 1 ? reader.GetString()! : throw new JsonException("failed the second time");
    }

    public override void Write(Utf8JsonWriter writer, string value, JsonSerializerOptions options)
    {
        writer.WriteStringValue(value);
    }
}

file sealed class OnceFailingConverter : JsonConverter<string>
{
    private int _reads;

    public override string Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        return ++_reads == 2 ? throw new JsonException("failed once") : reader.GetString()!;
    }

    public override void Write(Utf8JsonWriter writer, string value, JsonSerializerOptions options)
    {
        writer.WriteStringValue(value);
    }
}

file sealed class Named
{
    public string? Name { get; set; }
}

file sealed class Span : IValidatableObject
{
    public int EndTime { get; set; }

    public int Start { get; set; }

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (Start < 0)
        {
            yield return new("Start is negative.", ["Begin"]);
        }

        if (EndTime < Start)
        {
            yield return new("EndTime is before Start.", [nameof(EndTime)]);
        }
        else if (EndTime == Start)
        {
            yield return new("The span is empty.");
        }
    }
}

file sealed class Spans
{
    public List<Span> Items { get; set; } = [];
}

[MinAtMostMax]
file sealed class CheckedTwice : IBounds, IValidatableObject
{
    public int Max { get; set; }

    public int Min { get; set; }

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        yield return new("Max is too small.");
    }
}

[RequiredAnyOf(nameof(A), nameof(B))]
[RequiredAnyOf(nameof(C), nameof(D))]
file sealed class AnyOfTwice
{
    public int? A { get; set; }

    public int? B { get; set; }

    public int? C { get; set; }

    public int? D { get; set; }
}

[RequiredAnyOf(nameof(Hash))]
file sealed class AnyOfOne
{
    public string? Hash { get; set; }
}

[RequiredAnyOf(nameof(A), nameof(B), nameof(A))]
file sealed class AnyOfRepeat
{
    public string? A { get; set; }

    public string? B { get; set; }
}

[RequiredAnyOf]
file sealed class AnyOfEmpty
{
    public string? A { get; set; }
}

file sealed class WhenRepeated
{
    public OutputKind Kind { get; set; }

    [RequiredWhen(nameof(Kind), OutputKind.File, OutputKind.File)]
    public string? Path { get; set; }
}

[MinAtMostMax]
file sealed class SecondTimeBounds : IBounds
{
    public int Max { get; set; }

    public int Min { get; set; }

    [JsonConverter(typeof(SecondTimeConverter))]
    public string? Value { get; set; }
}

file sealed class HoldsSecondTimeBounds
{
    public SecondTimeBounds? Bounds { get; set; }
}

file sealed class HoldsPopulatedSecondTimeBounds
{
    [JsonObjectCreationHandling(JsonObjectCreationHandling.Populate)]
    public SecondTimeBounds? Bounds { get; set; } = new() { Max = 10 };
}

[MinAtMostMax]
file sealed class OnceFailingBounds : IBounds
{
    public int Max { get; set; }

    public int Min { get; set; }

    [JsonConverter(typeof(OnceFailingConverter))]
    public string? Value { get; set; }
}

file sealed class HoldsOnceFailingBounds
{
    public OnceFailingBounds? Bounds { get; set; }
}

file sealed class HoldsCheckedSecondTime
{
    [NotNullValue]
    public SecondTime? Inner { get; set; }
}

file sealed class MapsBounds
{
    public Dictionary<string, Bounds> Map { get; set; } = [];
}

[MinAtMostMax]
file struct BoundsValue : IBounds
{
    public int Max { get; set; }

    public int Min { get; set; }
}

file sealed class HoldsBoundsValue
{
    public BoundsValue Bounds { get; set; }
}

[RequiredAnyOf(nameof(A), nameof(B))]
file class AnyOfBase
{
    public string? A { get; set; }

    public string? B { get; set; }
}

[RequiredAnyOf(nameof(C))]
file sealed class AnyOfDerived : AnyOfBase
{
    public string? C { get; set; }
}

[RequiredAnyOf(null!)]
file sealed class AnyOfNull
{
    public string? A { get; set; }
}

file sealed class Unexplained : IValidatableObject
{
    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        yield return new(null);
    }
}
