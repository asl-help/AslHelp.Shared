using AslHelp.Logging;
using AslHelp.Options.Binding;
using NUnit.Framework;
using System.Text.Json;
using System.Text.Json.Serialization;

using static AslHelp.Tests.Options.Binding.OptionsFixtures;

namespace AslHelp.Tests.Options.Binding;

[TestFixture]
public class OptionsValidatorTests
{
    [Test]
    public void ThrowIfMissingRequired_AWidgetWithEveryRequiredValue_Passes()
    {
        Assert.That(() => OptionsValidator.ThrowIfMissingRequired(CreateFull(), "The fixture"), Throws.Nothing);
    }

    // A missing required value is reported by its full path. It would otherwise surface deep inside the first read,
    // looking like a target that isn't ready.
    [Test]
    public void ThrowIfMissingRequired_AMissingRequiredValueInASection_ThrowsWithItsFullPath()
    {
        var widget = CreateFull();
        widget.Parts.Width = null;

        Assert.That(
            () => OptionsValidator.ThrowIfMissingRequired(widget, "The fixture"),
            Throws.TypeOf<JsonException>().With.Message.EqualTo("The fixture doesn't declare 'parts.full_width'."));
    }

    [Test]
    public void ThrowIfMissingRequired_AValueItsDecidingOptionCallsFor_ThrowsWithItsFullPath()
    {
        var widget = CreateFull();
        widget.Parts.Depth = null;

        Assert.That(
            () => OptionsValidator.ThrowIfMissingRequired(widget, "The fixture"),
            Throws.TypeOf<JsonException>().With.Message.EqualTo("The fixture doesn't declare 'parts.full_depth'."));
    }

    [TestCase("alpha")]
    [TestCase(null)]
    public void ThrowIfMissingRequired_AValueItsDecidingOptionDoesNotCallFor_Passes(string? kind)
    {
        var widget = CreateFull();
        widget.Kind = kind;
        widget.Parts.Depth = null;

        Assert.That(() => OptionsValidator.ThrowIfMissingRequired(widget, "The fixture"), Throws.Nothing);
    }

    [Test]
    public void ThrowIfMissingRequired_ADecidingValueInAnotherCase_StillCallsForTheValue()
    {
        var widget = CreateFull();
        widget.Kind = "BETA";
        widget.Parts.Depth = null;

        Assert.That(() => OptionsValidator.ThrowIfMissingRequired(widget, "The fixture"), Throws.TypeOf<JsonException>());
    }

    // A deciding choice compares by the spelling a document writes, so the mark reads the same as in the document.
    [Test]
    public void ThrowIfMissingRequired_ADecidingChoiceWithAListedSpelling_CallsForTheValue()
    {
        var widget = CreateFull();
        widget.Color = FixtureColor.Green;

        Assert.That(
            () => OptionsValidator.ThrowIfMissingRequired(widget, "The fixture"),
            Throws.TypeOf<JsonException>().With.Message.EqualTo("The fixture doesn't declare 'shade'."));
    }

    [Test]
    public void ThrowIfMissingRequired_ADecidingChoiceWithAnotherSpelling_Passes()
    {
        var widget = CreateFull();
        widget.Color = FixtureColor.Red;

        Assert.That(() => OptionsValidator.ThrowIfMissingRequired(widget, "The fixture"), Throws.Nothing);
    }

    [Test]
    public void ThrowIfMissingRequired_AMissingOptionalValue_Passes()
    {
        var widget = CreateFull();
        widget.Parts.Name = null;

        Assert.That(() => OptionsValidator.ThrowIfMissingRequired(widget, "The fixture"), Throws.Nothing);
    }

    [Test]
    public void ThrowIfMissingRequired_EntriesThatFollowTheirRules_Pass()
    {
        FixtureCatalog catalog = new()
        {
            Entries = [CreateEntry("steam"), new() { Name = "gog", Size = 64 }],
            Named = { ["epic"] = CreateEntry("epic") },
        };

        Assert.That(() => OptionsValidator.ThrowIfMissingRequired(catalog, "The fixture"), Throws.Nothing);
    }

    // The rules of an entry type hold for every entry of a list or a dictionary, which the error names by its path.
    [Test]
    public void ThrowIfMissingRequired_AnEntryWithoutARequiredValue_ThrowsWithItsPath()
    {
        FixtureCatalog catalog = new() { Entries = [CreateEntry("steam"), new() { Name = null, Size = 64 }] };

        Assert.That(
            () => OptionsValidator.ThrowIfMissingRequired(catalog, "The fixture"),
            Throws.TypeOf<JsonException>().With.Message.EqualTo("The fixture doesn't declare 'entries[1].name'."));
    }

    [Test]
    public void ThrowIfMissingRequired_AnEntryWithoutAnyOfItsOptions_ThrowsWithTheirPaths()
    {
        FixtureCatalog catalog = new() { Named = { ["epic"] = new() { Name = "epic" } } };

        Assert.That(
            () => OptionsValidator.ThrowIfMissingRequired(catalog, "The fixture"),
            Throws.TypeOf<JsonException>().With.Message.EqualTo("The fixture doesn't declare any of 'named.epic.hash', 'named.epic.size'."));
    }

    // A `null` entry sets nothing, so it misses every required value of its type.
    [Test]
    public void ThrowIfMissingRequired_ANullEntry_ThrowsWithItsFirstRequiredValue()
    {
        FixtureCatalog catalog = new() { Entries = [null] };

        Assert.That(
            () => OptionsValidator.ThrowIfMissingRequired(catalog, "The fixture"),
            Throws.TypeOf<JsonException>().With.Message.EqualTo("The fixture doesn't declare 'entries[0].name'."));
    }

    // A deciding choice compares by member, so a mark that lists the alias calls for the value of the named member.
    [Test]
    public void ThrowIfMissingRequired_AMarkListingAnAlias_CallsForTheValue()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(
                () => OptionsValidator.ThrowIfMissingRequired(new FixtureDecider { Level = LogLevel.Information }, "The fixture"),
                Throws.TypeOf<JsonException>().With.Message.EqualTo("The fixture doesn't declare 'note'."));
            Assert.That(
                () => OptionsValidator.ThrowIfMissingRequired(new FixtureDecider { Level = LogLevel.Debug }, "The fixture"),
                Throws.Nothing);
        }
    }

    [Test]
    public void ThrowIfMissingRequired_ADecidingOptionInASection_CallsForTheValue()
    {
        FixtureDecider decider = new() { Output = new() { Kind = "file" } };

        Assert.That(
            () => OptionsValidator.ThrowIfMissingRequired(decider, "The fixture"),
            Throws.TypeOf<JsonException>().With.Message.EqualTo("The fixture doesn't declare 'path'."));
    }

    // A section that isn't set has no deciding value, so nothing is required of it.
    [Test]
    public void ThrowIfMissingRequired_ADecidingOptionInAnUnsetSection_Passes()
    {
        Assert.That(() => OptionsValidator.ThrowIfMissingRequired(new FixtureDecider(), "The fixture"), Throws.Nothing);
    }

    // A misspelled key in a mark is a mistake in the options type, not in the document.
    [Test]
    public void ThrowIfMissingRequired_AMarkWithAKeyNoMemberBinds_ThrowsInvalidOperation()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(
                () => OptionsValidator.ThrowIfMissingRequired(new FixtureMisspelledDecider { Output = new() }, "The fixture"),
                Throws.InvalidOperationException.With.Message.EqualTo("FixtureOutput doesn't have a member the document calls 'knd'."));
            Assert.That(
                () => OptionsValidator.ThrowIfMissingRequired(new FixtureMisspelledAnyOf(), "The fixture"),
                Throws.InvalidOperationException.With.Message.Contains("'missing'"));
        }
    }

    // The rules of an entry type hold through lists in lists and lists in a dictionary.
    [Test]
    public void ThrowIfMissingRequired_AnEntryInNestedLists_ThrowsWithItsPath()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(
                () => OptionsValidator.ThrowIfMissingRequired(new FixtureNested { Grid = [[CreateEntry("a"), new() { Size = 1 }]] }, "The fixture"),
                Throws.TypeOf<JsonException>().With.Message.EqualTo("The fixture doesn't declare 'grid[0][1].name'."));
            Assert.That(
                () => OptionsValidator.ThrowIfMissingRequired(new FixtureNested { Groups = { ["a"] = [new() { Name = "b" }] } }, "The fixture"),
                Throws.TypeOf<JsonException>().With.Message.Contains("'groups.a[0].hash'"));
        }
    }

    [Test]
    public void ThrowIfMissingRequired_WithNoOptions_ThrowsForTheArgument()
    {
        Assert.That(() => OptionsValidator.ThrowIfMissingRequired(null!, "The fixture"), Throws.ArgumentNullException);
    }

    // The reader decides what an unset option means, so a sparse document passes as well as a full one.
    [Test]
    public void ValidateValues_ValuesThatFollowTheirRulesOrAreUnset_Pass()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(
                () => OptionsValidator.ValidateValues(new FixtureCatalog { Entries = [CreateEntry("steam"), null], Tags = ["fast"] }, "The fixture"),
                Throws.Nothing);
            Assert.That(() => OptionsValidator.ValidateValues(new FixtureCatalog(), "The fixture"), Throws.Nothing);
        }
    }

    [Test]
    public void ValidateValues_AnEntryValueThatBreaksItsRule_ThrowsWithItsPath()
    {
        FixtureCatalog catalog = new() { Named = { ["epic"] = new() { Name = "epic", Hash = "xyz" } } };

        Assert.That(
            () => OptionsValidator.ValidateValues(catalog, "The fixture"),
            Throws.TypeOf<JsonException>().With.Message.EqualTo(
                "The fixture declares the 'named.epic.hash' value 'xyz', which doesn't match the pattern '^[0-9a-f]{4}$'."));
    }

    // A mark on a list states the rule of each item.
    [Test]
    public void ValidateValues_AListItemThatBreaksTheRuleOfTheList_ThrowsWithItsPath()
    {
        FixtureCatalog catalog = new() { Tags = ["fast", "Slow"] };

        Assert.That(
            () => OptionsValidator.ValidateValues(catalog, "The fixture"),
            Throws.TypeOf<JsonException>().With.Message.Contains("'tags[1]' value 'Slow'"));
    }

    // A mark on nested lists states the rule of each innermost item, and an entry deep inside follows its own rules.
    [Test]
    public void ValidateValues_AnItemInNestedLists_ThrowsWithItsPath()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(
                () => OptionsValidator.ValidateValues(new FixtureNested { Words = [["a"], ["b", "C"]] }, "The fixture"),
                Throws.TypeOf<JsonException>().With.Message.Contains("'words[1][1]' value 'C'"));
            Assert.That(
                () => OptionsValidator.ValidateValues(new FixtureNested { Groups = { ["g"] = [new() { Name = "n", Hash = "xyz" }] } }, "The fixture"),
                Throws.TypeOf<JsonException>().With.Message.Contains("'groups.g[0].hash' value 'xyz'"));
            Assert.That(
                () => OptionsValidator.ValidateValues(new FixtureNested { Words = [["a"]], Grid = [[CreateEntry("e")]] }, "The fixture"),
                Throws.Nothing);
        }
    }

    [Test]
    public void ValidateValues_WithNoOptions_ThrowsForTheArgument()
    {
        Assert.That(() => OptionsValidator.ValidateValues(null!, "The fixture"), Throws.ArgumentNullException);
    }

    // The keys a document may use are exactly the members the serializer binds, so every key accepted here binds.
    [Test]
    public void ValidateKeys_EveryKeyTheSerializerBinds_Passes()
    {
        string json = """
            { "title": "Game", "label": "n", "includedField": 1, "parts": { "full_width": 2, "name": 3 }, "leaf": { "anything": 4 } }
            """;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(() => OptionsValidator.ValidateKeys(Parse(json), typeof(FixtureMembers)), Throws.Nothing);
            Assert.That(() => JsonSerializer.Deserialize<FixtureMembers>(json, Strict()), Throws.Nothing);
        }
    }

    // An unknown key fails with the keys that exist. A typo would otherwise merge silently, the same as never
    // writing the value.
    [TestCase("name")]
    [TestCase("plainField")]
    public void ValidateKeys_AKeyTheSerializerDoesNotBind_ThrowsWithTheKeysThatExist(string key)
    {
        var element = Parse($$"""{ "{{key}}": null }""");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(
                () => OptionsValidator.ValidateKeys(element, typeof(FixtureMembers)),
                Throws.InstanceOf<JsonException>().With.Message.EqualTo(
                    $"The document has an unknown option '{key}'. Use one of label, parts, leaf, leaves, named, includedField, title."));
            Assert.That(() => JsonSerializer.Deserialize<FixtureMembers>(element, Strict()), Throws.InstanceOf<JsonException>());
        }
    }

    // The serializer reads a key that matches an ignored member and drops its value. The check refuses it, since a
    // value that goes nowhere is the same mistake as a typo.
    [Test]
    public void ValidateKeys_AKeyOfAnIgnoredMember_ThrowsThoughTheSerializerDropsIt()
    {
        var element = Parse("""{ "ignored": "x" }""");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(
                () => OptionsValidator.ValidateKeys(element, typeof(FixtureMembers)),
                Throws.InstanceOf<JsonException>().With.Message.Contains("'ignored'"));
            Assert.That(JsonSerializer.Deserialize<FixtureMembers>(element, Strict())!.Ignored, Is.Null);
        }
    }

    // Every object the serializer binds is checked, inside a list or a dictionary as well as directly below a member.
    [TestCase("""{ "parts": { "nam": 1 } }""", "parts", "nam")]
    [TestCase("""{ "leaf": { "anythng": 1 } }""", "leaf", "anythng")]
    [TestCase("""{ "leaves": [{ "anything": 1 }, { "anythng": 1 }] }""", "leaves[1]", "anythng")]
    [TestCase("""{ "named": { "first": { "anythng": 1 } } }""", "named.first", "anythng")]
    public void ValidateKeys_AnUnknownKeyInANestedObject_ThrowsWithThePathOfTheObject(string json, string path, string key)
    {
        Assert.That(
            () => OptionsValidator.ValidateKeys(Parse(json), typeof(FixtureMembers)),
            Throws.InstanceOf<JsonException>().With.Message.StartsWith($"The '{path}' object has an unknown option '{key}'."));
    }

    // The serializer routes every key the type does not declare into extension data, so the object takes any key.
    [Test]
    public void ValidateKeys_AnObjectWithExtensionData_TakesAnyKey()
    {
        var element = Parse("""{ "retained": "k", "foo:bar": { "x": 1 } }""");

        Assert.That(() => OptionsValidator.ValidateKeys(element, typeof(FixtureOpen)), Throws.Nothing);
    }

    // A document may add keys around the type at its root, such as the schema pointer, but nowhere else.
    [Test]
    public void ValidateKeys_AnEnvelopeKey_PassesAtTheRootOnly()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(
                () => OptionsValidator.ValidateKeys(Parse("""{ "$schema": "x" }"""), typeof(FixtureMembers), "$schema"),
                Throws.Nothing);
            Assert.That(
                () => OptionsValidator.ValidateKeys(Parse("""{ "parts": { "$schema": "x" } }"""), typeof(FixtureMembers), "$schema"),
                Throws.InstanceOf<JsonException>().With.Message.Contains("'$schema'"));
        }
    }

    // A member with a converter of its own binds whatever the converter takes, so neither keys nor numbers are checked.
    [Test]
    public void ValidateKeys_AMemberWithAConverterOfItsOwn_IsLeftToTheConverter()
    {
        var element = Parse("""{ "leaf": { "unknown": 1 }, "length": "abc" }""");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(() => OptionsValidator.ValidateKeys(element, typeof(FixtureConverted)), Throws.Nothing);
            Assert.That(OptionsBinder.Deserialize<FixtureConverted>(element)!.Length, Is.EqualTo(3));
        }
    }

    [Test]
    public void ValidateKeys_SomethingOtherThanAnObject_HasNoKeysToCheck()
    {
        Assert.That(() => OptionsValidator.ValidateKeys(Parse("[1, 2]"), typeof(FixtureMembers)), Throws.Nothing);
    }

    private static JsonElement Parse(string json)
    {
        using var document = JsonDocument.Parse(json);

        return document.RootElement.Clone();
    }

    // Binds the way an options file does, refusing a key no member takes.
    private static JsonSerializerOptions Strict()
    {
        return new(OptionsBinder.Options) { UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow };
    }
}
