using AslHelp.Options.Errors;
using Json.Schema;
using NUnit.Framework;
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace AslHelp.Options.Tests;

[TestFixture]
public class OptionsReaderNullTests
{
    private static readonly OptionsReaderSettings _nullDocument = new() { AllowNullDocument = true };

    private static readonly OptionsReaderSettings _oblivious = new(new JsonSerializerOptions(OptionsReaderSettings.Default.Json)
    {
        RespectNullableAnnotations = false,
    });

    // Documents that set null in each place of a member, read under both settings of RespectNullableAnnotations.
    private static IEnumerable<string> NullDocuments
    => [
        """{"Name":null}""",
        """{"NameNullable":null}""",
        """{"I32":null}""",
        """{"I32Nullable":null}""",
    ];

    // Documents that set a null item or value in each kind of collection.
    private static IEnumerable<string> NullItemDocuments
    => [
        """{"Array":[null]}""",
        """{"Labels":{"a":null}}""",
        """{"MaybeGrid":[[null]]}""",
        """{"MaybeGrid":[null]}""",
        """{"MaybeGroups":{"a":null}}""",
        """{"Names":[null]}""",
    ];

    // The preset refuses a null document for a class, because AllowNullDocument starts off.
    [Test]
    public void Default_AllowNullDocument_IsOff()
    {
        Assert.That(OptionsReaderSettings.Default.AllowNullDocument, Is.False);
    }

    // A null document reads as null for a class when the setting is on, as System.Text.Json reads it.
    [Test]
    public void Read_NullDocumentWithAllowNullDocument_ReturnsNull()
    {
        var widget = OptionsReader.Read<Widget>("null", "a.jsonc", _nullDocument).Unwrap();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(widget, Is.Null);
            Assert.That(JsonSerializer.Deserialize<Widget>("null", _nullDocument.Json), Is.Null);
        }
    }

    // A null document for a struct fails under the setting, because a struct can't be null.
    [Test]
    public void Read_NullDocumentForAStructWithAllowNullDocument_ReturnsNullNotAllowed()
    {
        var error = ((OptionsErrors)OptionsReader.Read<Point>("null", "a.jsonc", _nullDocument).UnwrapErr()).Errors.Single();

        Assert.That((error.Kind, error.Path), Is.EqualTo((OptionsErrorKind.NullNotAllowed, "")));
    }

    // The schema takes a null document exactly when the reader takes it.
    [Test]
    public void Export_AllowNullDocument_SchemaTakesANullDocument()
    {
        var withSetting = OptionsSchemaExporter.Export<Widget>("Widget", _nullDocument);
        var without = OptionsSchemaExporter.Export<Widget>("Widget", OptionsReaderSettings.Default);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(Accepts(withSetting, "null"), Is.True);
            Assert.That(Accepts(withSetting, """{"size":1}"""), Is.True);
            Assert.That(Accepts(withSetting, """{"zz":1}"""), Is.False);
            Assert.That(Accepts(without, "null"), Is.False);
        }
    }

    // A read of several types under the setting binds each type when every type is a class.
    [Test]
    public void Read_SeveralTypesWithAllowNullDocument_BindsEachType()
    {
        Type[] types = [typeof(Skipping), typeof(Closed)];

        var values = OptionsReader.Read(_nullDocument, types, OptionsSource.Json("""{"a":2,"b":3}""", "a.jsonc")).Unwrap();

        Assert.That((((Skipping)values[0]).A, ((Closed)values[1]).B), Is.EqualTo((2, 3)));
    }

    // An object source of a nullable struct root takes an instance of the struct, which is what a boxed value is.
    [Test]
    public void Read_ObjectSourceOfANullableStructRoot_BindsTheInstance()
    {
        Spot instance = new() { X = 1 };

        var spot = OptionsReader.Read<Spot?>(OptionsSource.Object(instance, "code")).Unwrap();

        Assert.That(spot?.X, Is.EqualTo(1));
    }

    // An object source writes a null item of a list whose items are nullable. The read binds it.
    [Test]
    public void Read_ObjectSourceWithANullItemOfANullableList_BindsIt()
    {
        Nulls instance = new() { MaybeNames = ["a", null] };

        var nulls = OptionsReader.Read<Nulls>(OptionsSource.Object(instance, "code")).Unwrap();

        Assert.That(nulls.MaybeNames, Is.EqualTo(["a", null]));
    }

    // A null for a member reads exactly when System.Text.Json reads it, with and without RespectNullableAnnotations.
    [Test]
    public void Read_NullForAMember_MatchesSystemTextJson([ValueSource(nameof(NullDocuments))] string json, [Values] bool respect)
    {
        var settings = respect ? OptionsProfiles.Strict.Settings : new(new JsonSerializerOptions());

        bool readerAccepts = OptionsReader.Read<Scalars>(json, "a.jsonc", settings).IsOk;

        Assert.That(readerAccepts, Is.EqualTo(Deserializes<Scalars>(json, settings.Json)));
    }

    // Without RespectNullableAnnotations every reference item takes null, as System.Text.Json reads it.
    [Test]
    public void Read_NullItemWithoutRespectNullableAnnotations_MatchesSystemTextJson([ValueSource(nameof(NullItemDocuments))] string json)
    {
        var settings = OptionsProfiles.Stj.Settings;

        bool readerAccepts = OptionsReader.Read<Nulls>(json, "a.jsonc", settings).IsOk;

        Assert.That(readerAccepts, Is.EqualTo(Deserializes<Nulls>(json, settings.Json)).And.True);
    }

    // The default settings refuse a null item of a List<string>, which System.Text.Json reads under the same options.
    [Test]
    public void Read_NullItemOfAStringListByDefault_FailsWhereSystemTextJsonBinds()
    {
        var settings = OptionsReaderSettings.Default;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(OptionsReader.Read<Nulls>("""{"names":[null]}""", "a.jsonc", settings).IsOk, Is.False);
            Assert.That(JsonSerializer.Deserialize<Nulls>("""{"names":[null]}""", settings.Json)!.Names![0], Is.Null);
        }
    }

    // The preset with RespectNullableAnnotations off takes null for a string member and for a string item.
    [Test]
    public void Read_RespectNullableAnnotationsOff_TakesNullForReferences()
    {
        var nulls = OptionsReader.Read<Nulls>("""{"array":[null],"labels":{"a":null}}""", "a.jsonc", _oblivious).Unwrap();
        var scalars = OptionsReader.Read<Scalars>("""{"name":null}""", "a.jsonc", _oblivious).Unwrap();

        using (Assert.EnterMultipleScope())
        {
            Assert.That((nulls.Array[0], nulls.Labels["a"]), Is.EqualTo(((string?)null, (string?)null)));
            Assert.That(scalars.Name, Is.Null);
        }
    }

    // The schema of a member puts null into its items exactly where the annotation of the member allows it.
    [Test]
    public void Export_NullableItems_FollowTheAnnotationOfEachMember()
    {
        var schema = OptionsSchemaExporter.Export<Nulls>("Nulls", OptionsReaderSettings.Default);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(Accepts(schema, """{"maybeNames":[null]}"""), Is.True);
            Assert.That(Accepts(schema, """{"maybeGrid":[[null]]}"""), Is.True);
            Assert.That(Accepts(schema, """{"loose":[null]}"""), Is.True);
            Assert.That(Accepts(schema, """{"names":[null]}"""), Is.False);
            Assert.That(Accepts(schema, """{"maybeGrid":[null]}"""), Is.False);
        }
    }

    // The reader and the schema follow the annotation of an interface, nullable struct, jagged array or generic class member.
    [TestCase("""{"maybeView":[null]}""", true)]
    [TestCase("""{"view":[null]}""", false)]
    [TestCase("""{"maybeSequence":[null]}""", true)]
    [TestCase("""{"maybeLookup":{"a":null}}""", true)]
    [TestCase("""{"lookup":{"a":null}}""", false)]
    [TestCase("""{"maybeFrozen":[null]}""", true)]
    [TestCase("""{"frozen":[null]}""", false)]
    [TestCase("""{"jagged":[null]}""", true)]
    [TestCase("""{"jagged":[[null]]}""", false)]
    [TestCase("""{"maybeMaps":[{"a":null}]}""", true)]
    [TestCase("""{"maybeMaps":[null]}""", false)]
    [TestCase("""{"maybeFirst":[null]}""", true)]
    [TestCase("""{"maybeSecond":[null]}""", false)]
    [TestCase("""{"tagged":[null]}""", true)]
    public void Read_NullItem_ReaderAndSchemaFollowTheAnnotation(string json, bool expected)
    {
        bool readerAccepts = OptionsReader.Read<NullShapes>(json, "a.jsonc").IsOk;
        bool schemaAccepts = Accepts(OptionsSchemaExporter.Export<NullShapes>("NullShapes", OptionsReaderSettings.Default), json);

        Assert.That((readerAccepts, schemaAccepts), Is.EqualTo((expected, expected)));
    }

    // A public field reads the annotation of its items like a property does.
    [TestCase("""{"maybe":[null]}""", true)]
    [TestCase("""{"names":[null]}""", false)]
    public void Read_NullItemOfAField_FollowsTheAnnotation(string json, bool expected)
    {
        OptionsReaderSettings settings = new(new JsonSerializerOptions(OptionsReaderSettings.Default.Json) { IncludeFields = true });

        Assert.That(OptionsReader.Read<NullFields>(json, "a.jsonc", settings).IsOk, Is.EqualTo(expected));
    }

    // The items of a member that a constructor sets follow the annotation of the parameter, which receives the value.
    [Test]
    public void Read_NullItemThatTheParameterAllows_Binds()
    {
        var split = OptionsReader.Read<SplitAnnotations>("""{"names":[null]}""", "a.jsonc").Unwrap();

        Assert.That(split.Names, Is.EqualTo(new string?[] { null }));
    }

    // A member in a file without nullable annotations takes null for itself and its items, as System.Text.Json reads it.
    [TestCase("""{"names":null}""")]
    [TestCase("""{"names":[null]}""")]
    public void Read_NullInAnObliviousMember_Binds(string json)
    {
        Assert.That(OptionsReader.Read<ObliviousNames>(json, "a.jsonc").IsOk, Is.True);
    }

    // A null document reads as null for a list root when the setting is on, and fails without it.
    [Test]
    public void Read_NullDocumentForAListRoot_FollowsTheSetting()
    {
        var withSetting = OptionsReader.Read<List<string>>("null", "a.jsonc", _nullDocument);
        var error = ((OptionsErrors)OptionsReader.Read<List<string>>("null", "a.jsonc").UnwrapErr()).Errors.Single();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(withSetting.Unwrap(), Is.Null);
            Assert.That((error.Kind, error.Path), Is.EqualTo((OptionsErrorKind.NullNotAllowed, "")));
        }
    }

    // The reader and the schema of several types refuse a null document under the setting.
    [Test]
    public void Read_NullDocumentForSeveralTypesWithAllowNullDocument_FailsInReaderAndSchema()
    {
        Type[] types = [typeof(Skipping), typeof(Closed)];

        bool readerAccepts = OptionsReader.Read(_nullDocument, types, OptionsSource.Json("null", "a.jsonc")).IsOk;
        bool schemaAccepts = Accepts(OptionsSchemaExporter.Export(types, "Parts", _nullDocument), "null");

        Assert.That((readerAccepts, schemaAccepts), Is.EqualTo((false, false)));
    }

    // A null override replaces the base. A later source starts over after a null, as for a nullable struct root.
    [Test]
    public void Read_NullDocumentInALayerWithAllowNullDocument_StartsOver()
    {
        var replaced = OptionsReader.Read<Widget>(_nullDocument, OptionsSource.Json("""{"size":1}""", "a"), OptionsSource.Json("null", "b"));
        var restarted = OptionsReader.Read<Widget>(_nullDocument, OptionsSource.Json("null", "a"), OptionsSource.Json("""{"size":2}""", "b"));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(replaced.Unwrap(), Is.Null);
            Assert.That(restarted.Unwrap().Size, Is.EqualTo(2));
        }
    }

    // A member and the items of an unconstrained type parameter take null, as System.Text.Json reads them.
    [Test]
    public void Read_NullForATypeParameter_Binds()
    {
        bool item = OptionsReader.Read<Holder<string>>("""{"items":[null]}""", "a.jsonc").IsOk;
        bool member = OptionsReader.Read<Holder<string>>("""{"value":null}""", "a.jsonc").IsOk;
        bool stj = Deserializes<Holder<string>>("""{"value":null}""", OptionsReaderSettings.Default.Json);

        Assert.That((item, member, stj), Is.EqualTo((true, true, true)));
    }

    // Reads that build the contract of 1 type at once agree, because each build reads the annotations with its own context.
    [Test]
    public void Read_SameTypeFromSeveralThreadsAtOnce_EachRefusesTheSameItem()
    {
        OptionsReaderSettings settings = new();

        var verdicts = Enumerable.Range(0, 8)
            .AsParallel()
            .Select(_ => OptionsReader.Read<Nulls>("""{"maybeNames":[null],"names":[null]}""", "a.jsonc", settings).IsOk)
            .ToArray();

        Assert.That(verdicts, Is.All.False);
    }

    private static bool Accepts(JsonObject schema, string json)
    {
        using var document = JsonDocument.Parse(json);
        return JsonSchema.FromText(schema.ToJsonString()).Evaluate(document.RootElement, new EvaluationOptions()).IsValid;
    }

    private static bool Deserializes<T>(string json, JsonSerializerOptions options)
    {
        try
        {
            _ = JsonSerializer.Deserialize<T>(json, options);
            return true;
        }
        catch (JsonException)
        {
            return false;
        }
    }
}

file struct Spot
{
    public int? X { get; set; }
}

file sealed class NullShapes
{
    public ImmutableArray<string>? Frozen { get; set; }

    public string[]?[] Jagged { get; set; } = [];

    public IReadOnlyDictionary<string, string> Lookup { get; set; } = new Dictionary<string, string>();

    public Pair<string?, string> MaybeFirst { get; set; } = [];

    public ImmutableArray<string?>? MaybeFrozen { get; set; }

    public IReadOnlyDictionary<string, string?> MaybeLookup { get; set; } = new Dictionary<string, string?>();

    public List<Dictionary<string, string?>> MaybeMaps { get; set; } = [];

    public Pair<string, string?> MaybeSecond { get; set; } = [];

    public IEnumerable<string?> MaybeSequence { get; set; } = [];

    public IReadOnlyList<string?> MaybeView { get; set; } = [];

    public Tagged<string> Tagged { get; set; } = [];

    public IReadOnlyList<string> View { get; set; } = [];
}

// Takes its items from the first type argument, so the annotation of the second one doesn't apply to them.
file sealed class Pair<TItem, TOther> : List<TItem>;

// Derives from a list of strings, so its type argument isn't the type of the items.
file sealed class Tagged<TTag> : List<string>;

file sealed class NullFields
{
    public List<string?> Maybe = [];

    public List<string> Names = [];
}

file sealed class SplitAnnotations(
    List<string?> names)
{
    public List<string> Names { get; } = names!;
}

file sealed class Holder<T>
{
    public List<T> Items { get; set; } = [];

    public T Value { get; set; } = default!;
}

#nullable disable
file sealed class ObliviousNames
{
    public List<string> Names { get; set; } = [];
}
#nullable restore
