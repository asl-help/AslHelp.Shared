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

    // A null in a list or dictionary that reaches itself through its items fails where the annotation of the member doesn't allow it.
    [TestCase("""{"links":[null]}""", "links[0]")]
    [TestCase("""{"links":[{"next":[null]}]}""", "links[0].next[0]")]
    [TestCase("""{"maybeLinks":[{"next":[null]}]}""", "maybeLinks[0].next[0]")]
    [TestCase("""{"branches":{"a":null}}""", "branches.a")]
    [TestCase("""{"branches":{"a":{"children":{"b":null}}}}""", "branches.a.children.b")]
    [TestCase("""{"maybeBranches":{"a":{"children":{"b":null}}}}""", "maybeBranches.a.children.b")]
    [TestCase("""{"rows":[[null]]}""", "rows[0][0]")]
    [TestCase("""{"rows":[[{"rows":[[null]]}]]}""", "rows[0][0].rows[0][0]")]
    [TestCase("""{"shelves":{"a":[null]}}""", "shelves.a[0]")]
    [TestCase("""{"shelves":{"a":[{"shelves":{"b":[null]}}]}}""", "shelves.a[0].shelves.b[0]")]
    public void Read_NullInARecursiveCollection_ReturnsNullNotAllowed(string json, string path)
    {
        Assert.That(Messages<Recursions>(json), Is.EqualTo($"'{path}' can't be null."));
    }

    // A null in a recursive list or dictionary fails the same way when the read starts at the type of its items.
    [Test]
    public void Read_NullInARecursiveCollectionFromItsItemType_ReturnsNullNotAllowed()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Messages<Link>("""{"next":[null]}"""), Is.EqualTo("'next[0]' can't be null."));
            Assert.That(Messages<Link>("""{"next":[{"next":[null]}]}"""), Is.EqualTo("'next[0].next[0]' can't be null."));
            Assert.That(Messages<Branch>("""{"children":{"a":null}}"""), Is.EqualTo("'children.a' can't be null."));
            Assert.That(Messages<Branch>("""{"children":{"a":{"children":{"b":null}}}}"""), Is.EqualTo("'children.a.children.b' can't be null."));
            Assert.That(Messages<Cell>("""{"rows":[[{"rows":[[null]]}]]}"""), Is.EqualTo("'rows[0][0].rows[0][0]' can't be null."));
            Assert.That(
                Messages<Shelf>("""{"shelves":{"a":[{"shelves":{"b":[null]}}]}}"""),
                Is.EqualTo("'shelves.a[0].shelves.b[0]' can't be null."));
        }
    }

    // A recursive list or dictionary takes null where the annotation allows it, in the reader and in the schema.
    [TestCase("""{"maybeLinks":[null]}""")]
    [TestCase("""{"links":[{"maybeNext":[null]}]}""")]
    [TestCase("""{"maybeBranches":{"a":null}}""")]
    [TestCase("""{"branches":{"a":{"maybeChildren":{"b":null}}}}""")]
    [TestCase("""{"rows":[[{"maybeRows":[[null]]}]]}""")]
    [TestCase("""{"shelves":{"a":[{"maybeShelves":{"b":[null]}}]}}""")]
    public void Read_NullThatTheAnnotationAllowsInARecursiveCollection_Binds(string json)
    {
        bool readerAccepts = OptionsReader.Read<Recursions>(json, "a.jsonc").IsOk;
        bool schemaAccepts = Accepts(OptionsSchemaExporter.Export<Recursions>("Recursions", OptionsReaderSettings.Default), json);

        Assert.That((readerAccepts, schemaAccepts), Is.EqualTo((true, true)));
    }

    // Without RespectNullableAnnotations every item of a recursive list or dictionary takes null.
    [Test]
    public void Read_NullInARecursiveCollectionWithoutRespectNullableAnnotations_Binds()
    {
        string json = """{"links":[null,{"next":[null]}],"branches":{"a":null,"b":{"children":{"c":null}}},"rows":[[null]],"shelves":{"a":[null]}}""";

        Assert.That(OptionsReader.Read<Recursions>(json, "a.jsonc", _oblivious).IsOk, Is.True);
    }

    // A dictionary that reaches itself through 2 types refuses a null value that the annotation doesn't allow.
    [Test]
    public void Read_NullInACollectionThatReachesItselfThroughTwoTypes_ReturnsNullNotAllowed()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Messages<Route>("""{"hops":{"a":{"stop":{"hops":{"b":null}}}}}"""), Is.EqualTo("'hops.a.stop.hops.b' can't be null."));
            Assert.That(Messages<Route>("""{"hops":{"a":{"stop":{"maybeHops":{"b":null}}}}}"""), Is.Empty);
            Assert.That(
                Messages<Hop>("""{"stop":{"hops":{"a":{"stop":{"hops":{"b":null}}}}}}"""),
                Is.EqualTo("'stop.hops.a.stop.hops.b' can't be null."));
        }
    }

    // An array, an interface list and an interface dictionary that reach themselves follow the annotation of each member.
    [TestCase("""{"array":[{"array":[null]}]}""", "'array[0].array[0]' can't be null.")]
    [TestCase("""{"array":[{"maybeArray":[null]}]}""", "")]
    [TestCase("""{"list":[{"list":[null]}]}""", "'list[0].list[0]' can't be null.")]
    [TestCase("""{"list":[{"maybeList":[null]}]}""", "")]
    [TestCase("""{"forks":{"a":{"forks":{"b":null}}}}""", "'forks.a.forks.b' can't be null.")]
    [TestCase("""{"forks":{"a":{"maybeForks":{"b":null}}}}""", "")]
    public void Read_NullInARecursiveArrayOrInterfaceCollection_FollowsTheAnnotation(string json, string expected)
    {
        Assert.That(Messages<Grove>(json), Is.EqualTo(expected));
    }

    // A recursive list of a nullable struct takes null at every depth, because Nullable<T> allows it whatever the annotation.
    [Test]
    public void Read_NullInARecursiveListOfANullableStruct_Binds()
    {
        var rope = OptionsReader.Read<Rope>("""{"knots":[null,{"knots":[null]}]}""", "a.jsonc").Unwrap();

        Assert.That((rope.Knots[0], rope.Knots[1]?.Knots?[0]), Is.EqualTo(((Knot?)null, (Knot?)null)));
    }

    // A nullable member of a recursive dictionary takes null for itself but not for its values.
    [TestCase("""{"plain":{"a":{"children":null}}}""", "")]
    [TestCase("""{"plain":{"a":{"children":{"b":null}}}}""", "'plain.a.children.b' can't be null.")]
    [TestCase("""{"plain":{"a":null}}""", "'plain.a' can't be null.")]
    public void Read_NullForANullableRecursiveMember_FollowsTheAnnotationOfTheValues(string json, string expected)
    {
        Assert.That(Messages<Orchard>(json), Is.EqualTo(expected));
    }

    // A colon key into a recursive dictionary refuses a null value as the spelled-out key does.
    [Test]
    public void Read_NullThroughAColonKeyIntoARecursiveDictionary_ReturnsNullNotAllowed()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Messages<Recursions>("""{"branches:a":null}"""), Is.EqualTo("'branches.a' can't be null."));
            Assert.That(Messages<Recursions>("""{"maybeBranches:a":null}"""), Is.Empty);
        }
    }

    // A recursive list as the root keeps the annotations of the members inside it.
    [Test]
    public void Read_NullInsideARecursiveListRoot_ReturnsNullNotAllowed()
    {
        Assert.That(Messages<List<Link>>("""[{"next":[{"next":[null]}]}]"""), Is.EqualTo("'[0].next[0].next[0]' can't be null."));
    }

    // Reads that build the contract of the recursive collections at once agree, because each build completes its own copies.
    [Test]
    public void Read_RecursiveCollectionsFromSeveralThreadsAtOnce_EachRefusesTheSameValue()
    {
        OptionsReaderSettings settings = new();

        var paths = Enumerable.Range(0, 8)
            .AsParallel()
            .Select(_ => OptionsReader.Read<Recursions>("""{"links":[{"maybeNext":[null],"next":[null]}]}""", "a.jsonc", settings))
            .Select(static result => ((OptionsErrors)result.UnwrapErr()).Errors.Single().Path)
            .ToArray();

        Assert.That(paths, Is.All.EqualTo("links[0].next[0]"));
    }

    // The schema takes every document that the reader takes for collections that reach themselves through 2 types, arrays,
    // interfaces and nullable structs.
    [TestCase("""{"hops":{"a":{"stop":{"maybeHops":{"b":null}}}}}""", typeof(Route))]
    [TestCase("""{"array":[{"maybeArray":[null]}],"list":[{"maybeList":[null]}],"forks":{"a":{"maybeForks":{"b":null}}}}""", typeof(Grove))]
    [TestCase("""{"knots":[null,{"knots":[null]}]}""", typeof(Rope))]
    [TestCase("""{"plain":{"a":{"children":null}}}""", typeof(Orchard))]
    public void Export_RecursiveCollections_TakeWhatTheReaderTakes(string json, Type type)
    {
        bool readerAccepts = OptionsReader.Read(OptionsReaderSettings.Default, [type], OptionsSource.Json(json, "a.jsonc")).IsOk;
        bool schemaAccepts = Accepts(OptionsSchemaExporter.Export([type], "Root", OptionsReaderSettings.Default), json);

        Assert.That((readerAccepts, schemaAccepts), Is.EqualTo((true, true)));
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

    // Returns the messages of a read on separate lines, or an empty string when the read binds.
    private static string Messages<T>(string json)
    {
        var result = OptionsReader.Read<T>(json, "a.jsonc");

        return result.IsOk ? "" : string.Join("\n", ((OptionsErrors)result.UnwrapErr()).Errors.Select(static error => error.Message));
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

file sealed class Branch
{
    public Dictionary<string, Branch> Children { get; set; } = [];

    public Dictionary<string, Branch?> MaybeChildren { get; set; } = [];
}

file sealed class Link
{
    public List<Link?> MaybeNext { get; set; } = [];

    public List<Link> Next { get; set; } = [];
}

// Reaches each collection before the type of its items, so the build reaches each collection again from its own items.
file sealed class Recursions
{
    public Dictionary<string, Branch> Branches { get; set; } = [];

    public List<Link> Links { get; set; } = [];

    public Dictionary<string, Branch?> MaybeBranches { get; set; } = [];

    public List<Link?> MaybeLinks { get; set; } = [];

    public List<List<Cell>> Rows { get; set; } = [];

    public Dictionary<string, List<Shelf>> Shelves { get; set; } = [];
}

file sealed class Cell
{
    public List<List<Cell?>> MaybeRows { get; set; } = [];

    public List<List<Cell>> Rows { get; set; } = [];
}

file sealed class Shelf
{
    public Dictionary<string, List<Shelf?>> MaybeShelves { get; set; } = [];

    public Dictionary<string, List<Shelf>> Shelves { get; set; } = [];
}

// Reaches its dictionary before Hop, so the dictionary is reached again through Hop and Stop.
file sealed class Route
{
    public Dictionary<string, Hop> Hops { get; set; } = [];
}

file sealed class Hop
{
    public Stop Stop { get; set; } = new();
}

file sealed class Stop
{
    public Dictionary<string, Hop> Hops { get; set; } = [];

    public Dictionary<string, Hop?> MaybeHops { get; set; } = [];
}

// Reaches each collection before Twig, so the build reaches each collection again from Twig.
file sealed class Grove
{
    public Twig[] Array { get; set; } = [];

    public IReadOnlyDictionary<string, Twig> Forks { get; set; } = new Dictionary<string, Twig>();

    public IReadOnlyList<Twig> List { get; set; } = [];
}

file sealed class Twig
{
    public Twig[] Array { get; set; } = [];

    public IReadOnlyDictionary<string, Twig> Forks { get; set; } = new Dictionary<string, Twig>();

    public IReadOnlyList<Twig> List { get; set; } = [];

    public Twig?[] MaybeArray { get; set; } = [];

    public IReadOnlyDictionary<string, Twig?> MaybeForks { get; set; } = new Dictionary<string, Twig?>();

    public IReadOnlyList<Twig?> MaybeList { get; set; } = [];
}

file sealed class Rope
{
    public List<Knot?> Knots { get; set; } = [];
}

file struct Knot
{
    public List<Knot?>? Knots { get; set; }
}

file sealed class Orchard
{
    public Dictionary<string, Sapling> Plain { get; set; } = [];
}

file sealed class Sapling
{
    public Dictionary<string, Sapling>? Children { get; set; }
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
