using AslHelp.Options.Schema;
using AslHelp.Tests.Options.Binding;
using NUnit.Framework;
using System.Linq;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace AslHelp.Tests.Options.Schema;

// The schema comes off the serializer's contract, plus the few facts about a value that the contract lacks.
[TestFixture]
public partial class OptionsSchemaExporterTests
{
    private const string HexNumberPattern = "^-?0x[a-fA-F0-9]+$";

    // The schema files escape nothing past what JSON demands, so a `+` in a pattern reads the same here.
    private static readonly JsonSerializerOptions _relaxed = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    [Test]
    public void Export_AnOptionsType_OpensWithTheDraftAndTitle()
    {
        var schema = OptionsSchemaExporter.Export(typeof(FixtureOptions), "Fixture", allowColonKeys: false);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(schema["$schema"]!.GetValue<string>(), Is.EqualTo("https://json-schema.org/draft/2020-12/schema"));
            Assert.That(schema["title"]!.GetValue<string>(), Is.EqualTo("Fixture"));
            Assert.That(schema["additionalProperties"]!.GetValue<bool>(), Is.False);
        }
    }

    // A document at the root may point its editor at the schema, so only the root accepts `$schema`.
    [Test]
    public void Export_TheRoot_AcceptsTheSchemaPointer()
    {
        var properties = Properties();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(properties.First().Key, Is.EqualTo("$schema"));
            Assert.That(properties["$schema"]!["type"]!.GetValue<string>(), Is.EqualTo("string"));
            Assert.That(properties.Where(static p => p.Value?["properties"] is JsonObject section && section.ContainsKey("$schema")), Is.Empty);
        }
    }

    // A member's description survives the node a converter of the grammar writes in place of the exporter's own.
    [Test]
    public void Export_ADescribedMember_KeepsItsDescription()
    {
        var properties = Properties();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(properties["kept"]!["description"]!.GetValue<string>(), Is.EqualTo("A plain value."));
            Assert.That(properties["count"]!["description"]!.GetValue<string>(), Is.EqualTo("A whole number."));
            Assert.That(properties["level"]!["description"]!.GetValue<string>(), Is.EqualTo("The lowest level. A spelling matches ignoring case."));
        }
    }

    // The keys are the members the serializer binds, under the keys it binds them by.
    [Test]
    public void Export_TheKeys_AreTheOnesTheSerializerBinds()
    {
        var properties = Properties();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(properties.ContainsKey("kept"), Is.True);
            Assert.That(properties.ContainsKey("label"), Is.True);
            Assert.That(properties.ContainsKey("ignored"), Is.False);
            Assert.That(properties.ContainsKey("name"), Is.False);
        }
    }

    // An int binds through the hex converter, so it reads as a JSON number or as hex text.
    [Test]
    public void Export_AnInt_ReadsAsANumberOrHexText()
    {
        Assert.That(Properties()["count"]!["anyOf"]!.ToJsonString(_relaxed), Does.Contain("integer").And.Contain(HexNumberPattern).And.Contain("null"));
    }

    // A list or a dictionary binds each item through the converter of the grammar as well.
    [Test]
    public void Export_AListOrADictionaryOfConvertedValues_DescribesEachItem()
    {
        var properties = Properties();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(properties["sizes"]!["items"]!.ToJsonString(_relaxed), Does.Contain(HexNumberPattern));
            Assert.That(properties["fields"]!["additionalProperties"]!.ToJsonString(_relaxed), Does.Contain(HexNumberPattern));
            Assert.That(properties["levels"]!["items"]!["enum"]!.AsArray(), Has.Count.EqualTo(11));
        }
    }

    // The binder routes any key an object with extension data does not declare there, so the schema takes it too.
    [Test]
    public void Export_AnObjectWithExtensionData_TakesAnyKey()
    {
        Assert.That(Properties()["open"]!["additionalProperties"]!.GetValue<bool>(), Is.True);
    }

    [Test]
    public void Export_AChoice_ListsItsNamesAndAliases()
    {
        Assert.That(
            Properties()["fallback"]!["enum"]!.AsArray().Select(static spelling => spelling!.GetValue<string>()),
            Is.EqualTo(["trace", "debug", "information", "warning", "error", "off", "trce", "dbug", "info", "warn", "fail"]));
    }

    [Test]
    public void Export_ANullableChoice_TakesNullToo()
    {
        var level = Properties()["level"]!;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(level["type"]!.ToJsonString(), Is.EqualTo("""["string","null"]"""));
            Assert.That(level["enum"]!.AsArray().Last(), Is.Null);
        }
    }

    // The schema states the rules the required check reads, so an editor flags an entry the plugin would refuse.
    [Test]
    public void Export_AnEntryType_StatesItsRequiredOptionsAndItsAnyOf()
    {
        var entry = Properties()["catalog"]!["properties"]!["entries"]!["items"]!;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(entry["required"]!.ToJsonString(), Is.EqualTo("""["name"]"""));
            Assert.That(entry["anyOf"]!.ToJsonString(), Is.EqualTo("""[{"required":["hash"]},{"required":["size"]}]"""));
        }
    }

    [Test]
    public void Export_AValidationMark_WritesItsRuleIntoTheValueOrEachItem()
    {
        var catalog = Properties()["catalog"]!["properties"]!;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(catalog["entries"]!["items"]!["properties"]!["hash"]!["pattern"]!.GetValue<string>(), Is.EqualTo("^[0-9a-f]{4}$"));
            Assert.That(catalog["tags"]!["items"]!["pattern"]!.GetValue<string>(), Is.EqualTo("^[a-z]+$"));
        }
    }

    // `ColonKeys.Expand` expands a colon key in every object of an options type, an item of a list or a value of a
    // dictionary included, so exactly those objects take it.
    [Test]
    public void Export_WithColonKeys_LetsEveryObjectOfAnOptionsTypeTakeThem()
    {
        var schema = OptionsSchemaExporter.Export(typeof(FixtureOptions), "Fixture", allowColonKeys: true);
        var properties = schema["properties"]!;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(schema["patternProperties"], Is.Not.Null);
            Assert.That(properties["catalog"]!["patternProperties"], Is.Not.Null);
            Assert.That(properties["catalog"]!["properties"]!["entries"]!["items"]!["patternProperties"], Is.Not.Null);
            Assert.That(properties["nodes"]!["additionalProperties"]!["patternProperties"], Is.Not.Null);
            Assert.That(properties["nodes"]!["patternProperties"], Is.Null);
            Assert.That(properties["open"]!["patternProperties"], Is.Null);
            Assert.That(Properties()["catalog"]!["patternProperties"], Is.Null);
        }
    }

    // A mark on nested lists states the rule of each innermost item, as the validator reads it.
    [Test]
    public void Export_AValidationMarkOnNestedLists_WritesItsRuleIntoTheInnermostItems()
    {
        var words = OptionsSchemaExporter.Export(typeof(FixtureNested), "Fixture", allowColonKeys: false)["properties"]!["words"]!;

        Assert.That(words["items"]!["items"]!["pattern"]!.GetValue<string>(), Is.EqualTo("^[a-z]+$"));
    }

    // A member with a converter of its own takes whatever the converter reads, so the grammar's spellings stay out.
    [Test]
    public void Export_AMemberWithAConverterOfItsOwn_LeavesTheGrammarOut()
    {
        var length = OptionsSchemaExporter.Export(typeof(FixtureConverted), "Fixture", allowColonKeys: false)["properties"]!["length"]!;

        Assert.That(length.GetValueKind(), Is.EqualTo(JsonValueKind.True));
    }

    // A type that contains itself refers back to where it was first written, which already has everything below it.
    [Test]
    public void Export_ATypeContainingItself_RefersBackWithoutAddingToTheReference()
    {
        var children = Properties(allowColonKeys: true)["nodes"]!["additionalProperties"]!["properties"]!["children"]!["additionalProperties"]!;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(children["$ref"]!.GetValue<string>(), Is.EqualTo("#/properties/nodes/additionalProperties"));
            Assert.That(children["patternProperties"], Is.Null);
        }
    }

    [Test]
    public void Export_WithNoType_ThrowsSayingTheArgument()
    {
        Assert.That(
            () => OptionsSchemaExporter.Export(null!, "Fixture", allowColonKeys: false),
            Throws.ArgumentNullException.With.Property("ParamName").EqualTo("type"));
    }

    private static JsonObject Properties(bool allowColonKeys = false)
    {
        return OptionsSchemaExporter.Export(typeof(FixtureOptions), "Fixture", allowColonKeys)["properties"]!.AsObject();
    }
}
