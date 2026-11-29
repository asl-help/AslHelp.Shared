using AslHelp.Options.Binding;
using NUnit.Framework;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace AslHelp.Tests.Options.Binding;

[TestFixture]
public class ColonKeysTests
{
    [Test]
    public void Expand_ASingleColonKey_BecomesANestedObject()
    {
        Assert.That(Expand("""{ "chapters:label": "0x20" }"""), Is.EqualTo("""{"chapters":{"label":"0x20"}}"""));
    }

    [Test]
    public void Expand_AColonKey_MergesIntoASpelledOutSibling()
    {
        Assert.That(
            Expand("""{ "chapters": { "label": "Chapters" }, "chapters:enabled": false }"""),
            Is.EqualTo("""{"chapters":{"label":"Chapters","enabled":false}}"""));
    }

    [Test]
    public void Expand_TwoSegments_NestTwice()
    {
        Assert.That(Expand("""{ "child:chapters:label": "x" }"""), Is.EqualTo("""{"child":{"chapters":{"label":"x"}}}"""));
    }

    [Test]
    public void Expand_AKeyInsideASection_ExpandsThereToo()
    {
        Assert.That(Expand("""{ "child": { "chapters:label": "x" } }"""), Is.EqualTo("""{"child":{"chapters":{"label":"x"}}}"""));
    }

    // An item of a list of options binds like a section, so it takes colon keys the same way.
    [Test]
    public void Expand_AKeyInAListItem_ExpandsAndBinds()
    {
        var node = JsonNode.Parse("""{ "items": [{ "title": "a" }, { "chapters:label": "x" }] }""");

        ColonKeys.Expand(node, typeof(FixtureLayout));

        var layout = OptionsBinder.Deserialize<FixtureLayout>(JsonSerializer.SerializeToElement(node));

        Assert.That(layout!.Items![1].Chapters!.Label, Is.EqualTo("x"));
    }

    [Test]
    public void Expand_AKeyInNestedListItems_Expands()
    {
        Assert.That(Expand("""{ "grid": [[{ "chapters:label": "x" }]] }"""), Is.EqualTo("""{"grid":[[{"chapters":{"label":"x"}}]]}"""));
    }

    // A key of a dictionary names an entry, such as a path, so its colons stay.
    [TestCase("""{ "paths": { "C:\\Games": "x" } }""", """{"paths":{"C:\\Games":"x"}}""")]
    [TestCase("""{ "paths:C:\\Games": "x" }""", """{"paths":{"C:\\Games":"x"}}""")]
    [TestCase("""{ "named:a:b": { "title": "x" } }""", """{"named":{"a:b":{"title":"x"}}}""")]
    public void Expand_AKeyOfADictionary_StaysWhole(string json, string expected)
    {
        Assert.That(Expand(json), Is.EqualTo(expected));
    }

    [Test]
    public void Expand_AKeyInADictionaryValueOfOptions_Expands()
    {
        Assert.That(
            Expand("""{ "named": { "a:b": { "chapters:label": "x" } } }"""),
            Is.EqualTo("""{"named":{"a:b":{"chapters":{"label":"x"}}}}"""));
    }

    [Test]
    public void Expand_AnObjectOfATypeNotMarkedAsOptions_StaysAsItIs()
    {
        var node = JsonNode.Parse("""{ "anything:x": 1 }""");

        ColonKeys.Expand(node, typeof(FixtureLeaf));

        Assert.That(node!.ToJsonString(), Is.EqualTo("""{"anything:x":1}"""));
    }

    [Test]
    public void Expand_ALeafSetTwice_Teaches()
    {
        Assert.That(
            () => Expand("""{ "chapters": { "enabled": true }, "chapters:enabled": false }"""),
            Throws.InstanceOf<JsonException>().With.Message.EqualTo("The key 'chapters:enabled' sets 'enabled', which 'chapters' already sets."));
    }

    [Test]
    public void Expand_ALeafSetTwiceThroughTwoColonKeys_Teaches()
    {
        Assert.That(
            () => Expand("""{ "child": { "chapters:label": "a" }, "child:chapters:label": "b" }"""),
            Throws.InstanceOf<JsonException>().With.Message.Contains("'chapters:label'"));
    }

    [TestCase("""{ "title": "Foo", "title:x": 1 }""", "title:x")]
    [TestCase("""{ "title:x": 1 }""", "title:x")]
    [TestCase("""{ "items:0": {} }""", "items:0")]
    public void Expand_AKeyReachingThroughAValue_Teaches(string json, string key)
    {
        Assert.That(
            () => Expand(json),
            Throws.InstanceOf<JsonException>().With.Message.Contains($"'{key}'"));
    }

    // A member with a converter of its own reads its value whole, so a colon key can't reach into it.
    [Test]
    public void Expand_AKeyReachingIntoAMemberWithAConverterOfItsOwn_Teaches()
    {
        var node = JsonNode.Parse("""{ "leaf:anything": 1 }""");

        Assert.That(
            () => ColonKeys.Expand(node, typeof(FixtureConverted)),
            Throws.InstanceOf<JsonException>().With.Message.EqualTo("The key 'leaf:anything' reaches into 'leaf', whose value is not an object."));
    }

    [TestCase("chapters:")]
    [TestCase(":label")]
    [TestCase("child::title")]
    public void Expand_AKeyMissingANameAroundTheColon_Teaches(string key)
    {
        Assert.That(
            () => Expand($$"""{ "{{key}}": true }"""),
            Throws.InstanceOf<JsonException>().With.Message.EqualTo($"The key '{key}' is missing a name around a ':'."));
    }

    // Each name nests one level, so a long key would nest past what the serializer reads.
    [Test]
    public void Expand_AKeyWithMoreThan64Names_Throws()
    {
        string key = string.Join(":", Enumerable.Repeat("child", 64)) + ":title";

        Assert.That(
            () => Expand($$"""{ "{{key}}": "x" }"""),
            Throws.InstanceOf<JsonException>().With.Message.EqualTo($"The key '{key}' has more than 64 names."));
    }

    [Test]
    public void Expand_ADocumentDeeperThan64Levels_Throws()
    {
        JsonObject root = [];
        var current = root;

        for (int i = 0; i < 70; i++)
        {
            JsonObject child = [];
            current["child"] = child;
            current = child;
        }

        Assert.That(
            () => ColonKeys.Expand(root, typeof(FixtureLayout)),
            Throws.InstanceOf<JsonException>().With.Message.EqualTo("The document nests deeper than 64 levels."));
    }

    [Test]
    public void Expand_WithNoType_ThrowsForTheArgument()
    {
        Assert.That(() => ColonKeys.Expand(new JsonObject(), null!), Throws.ArgumentNullException);
    }

    private static string Expand(string json)
    {
        var node = JsonNode.Parse(json);

        ColonKeys.Expand(node, typeof(FixtureLayout));

        return node!.ToJsonString();
    }
}
