using Json.Schema;
using NUnit.Framework;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace AslHelp.Options.Tests;

[TestFixture]
public class OptionsSchemaExporterTests
{
    private static readonly JsonSerializerOptions _indented = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping, WriteIndented = true };

    private static readonly JsonSerializerOptions _relaxed = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    [Test]
    public void Export_OpensWithDraftAndTitle()
    {
        var schema = OptionsSchemaExporter.Export<Widget>("Widget settings");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(schema.Select(static pair => pair.Key).Take(4), Is.EqualTo(["$schema", "title", "type", "description"]));
            Assert.That((string?)schema["$schema"], Is.EqualTo("https://json-schema.org/draft/2020-12/schema"));
            Assert.That((string?)schema["title"], Is.EqualTo("Widget settings"));
            Assert.That((string?)schema["description"], Is.EqualTo("A widget."));
        }
    }

    // Only the root takes `$schema`, as in the reader.
    [Test]
    public void Export_Root_TakesTheSchemaKey()
    {
        var schema = OptionsSchemaExporter.Export<Widget>("x");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(Text(schema["properties"]!["$schema"]), Is.EqualTo("""{"type":"string"}"""));
            Assert.That(schema["$defs"]!["Output"]!["properties"]!.AsObject().ContainsKey("$schema"), Is.False);
        }
    }

    [Test]
    public void Description_OnMember()
    {
        Assert.That(
            (string?)OptionsSchemaExporter.Export<Widget>("x")["properties"]!["level"]!["description"],
            Is.EqualTo("The lowest level to log."));
    }

    [Test]
    public void Default_ForScalarsAndChoices()
    {
        var properties = OptionsSchemaExporter.Export<Defaults>("x")["properties"]!;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(Text(properties["size"]!["default"]), Is.EqualTo("64"));
            Assert.That(Text(properties["ratio"]!["default"]), Is.EqualTo("0.5"));
            Assert.That(Text(properties["name"]!["default"]), Is.EqualTo("\"main\""));
            Assert.That(Text(properties["enabled"]!["default"]), Is.EqualTo("true"));
            Assert.That(Text(properties["mode"]!["default"]), Is.EqualTo("\"debug-game\""));
            Assert.That(properties["missing"]!.AsObject().ContainsKey("default"), Is.False);
            Assert.That(properties["sinks"]!.AsObject().ContainsKey("default"), Is.False);
        }
    }

    // A type without a parameterless constructor doesn't have an instance to read the defaults from.
    [Test]
    public void Default_LeftOutWithoutAParameterlessConstructor()
    {
        Assert.That(OptionsSchemaExporter.Export<Rec>("x")["properties"]!["b"]!.AsObject().ContainsKey("default"), Is.False);
    }

    // Only a signed type takes a hex string with a minus sign.
    [TestCase("i8", -128L, 127UL, "^-?0[xX][0-9a-fA-F]+$")]
    [TestCase("u8", 0L, 255UL, "^0[xX][0-9a-fA-F]+$")]
    [TestCase("i32", int.MinValue, (ulong)int.MaxValue, "^-?0[xX][0-9a-fA-F]+$")]
    [TestCase("u64", 0L, ulong.MaxValue, "^0[xX][0-9a-fA-F]+$")]
    [TestCase("native", long.MinValue, (ulong)long.MaxValue, "^-?0[xX][0-9a-fA-F]+$")]
    [TestCase("nativeUnsigned", 0L, ulong.MaxValue, "^0[xX][0-9a-fA-F]+$")]
    public void Integer_NumberOrHexWithBounds(string key, long minimum, ulong maximum, string pattern)
    {
        var branches = OptionsSchemaExporter.Export<Scalars>("x")["properties"]![key]!["anyOf"]!;

        Assert.That(
            Text(branches),
            Is.EqualTo($$"""[{"type":"integer","minimum":{{minimum}},"maximum":{{maximum}}},{"type":"string","pattern":{{JsonSerializer.Serialize(pattern, _relaxed)}}}]"""));
    }

    // A `float` takes every number up to the midpoint where it rounds to infinity, so its bounds are exclusive.
    [TestCase("ratio", "\"minimum\":-1.7976931348623157E+308,\"maximum\":1.7976931348623157E+308")]
    [TestCase("single", "\"exclusiveMinimum\":-3.4028235677973366E+38,\"exclusiveMaximum\":3.4028235677973366E+38")]
    [TestCase("money", "\"minimum\":-79228162514264337593543950335,\"maximum\":79228162514264337593543950335")]
    public void Number_Bounds(string key, string bounds)
    {
        Assert.That(
            Text(OptionsSchemaExporter.Export<Scalars>("x")["properties"]![key]),
            Is.EqualTo($$"""{"type":"number",{{bounds}},"default":0}"""));
    }

    // The bounds are the text from the source. An infinite bound isn't in the schema.
    [Test]
    public void Range_BoundsAreTheDeclaredText()
    {
        var properties = OptionsSchemaExporter.Export<Bounds>("x")["properties"]!;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(Text(properties["money"]!["anyOf"]![0]!["allOf"]![1]), Is.EqualTo("""{"minimum":0.1,"maximum":0.3}"""));
            Assert.That(Text(properties["atMost"]!["anyOf"]![0]!["allOf"]![1]), Is.EqualTo("""{"maximum":5}"""));
            Assert.That(() => OptionsSchemaExporter.Export<Bounds>("x").ToJsonString(), Throws.Nothing);
        }
    }

    // A default without a JSON form isn't in the schema, and a `float` default has the digits of a `float`.
    [Test]
    public void Default_NotFiniteOrFloat()
    {
        var properties = OptionsSchemaExporter.Export<Defaults>("x")["properties"]!;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(properties["notANumber"]!.AsObject().ContainsKey("default"), Is.False);
            Assert.That(properties["infinite"]!.AsObject().ContainsKey("default"), Is.False);
            Assert.That(Text(properties["single"]!["default"]), Is.EqualTo("0.1"));
            Assert.That(properties["broken"]!.AsObject().ContainsKey("default"), Is.False);
        }
    }

    // An editor completes the names and aliases, but the schema takes any string.
    [Test]
    public void Choice_NamesThenAnyStringOrNumber()
    {
        Assert.That(
            Text(OptionsSchemaExporter.Export<Choices>("x")["properties"]!["level"]!["anyOf"]),
            Is.EqualTo(
                """[{"enum":["trace","debug","information","debug-game","info"]},{"type":"string"},"""
                + """{"type":"integer","minimum":-2147483648,"maximum":2147483647}]"""));
    }

    [Test]
    public void ChoiceNullable_TakesNull()
    {
        var branches = OptionsSchemaExporter.Export<Choices>("x")["properties"]!["levelNullable"]!["anyOf"]!.AsArray();

        Assert.That(Text(branches.Last()), Is.EqualTo("""{"type":"null"}"""));
    }

    // A flags enum takes a list or a single value.
    [Test]
    public void Flags_ArrayOfNames()
    {
        var sinks = OptionsSchemaExporter.Export<Choices>("x")["properties"]!["sinks"]!["anyOf"]!;

        using (Assert.EnterMultipleScope())
        {
            Assert.That((string?)sinks[0]!["type"], Is.EqualTo("array"));
            Assert.That(Text(sinks[0]!["items"]!["anyOf"]![0]), Is.EqualTo("""{"enum":["none","console","file","both","pipe"]}"""));
            Assert.That(Text(sinks[1]!["anyOf"]![0]), Is.EqualTo("""{"enum":["none","console","file","both","pipe"]}"""));
        }
    }

    [Test]
    public void ForeignAlias_InThatOptionsEnumOnly()
    {
        var properties = OptionsSchemaExporter.Export<Foreign>("x")["properties"]!;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(Text(properties["day"]!["anyOf"]![0]!["enum"]), Does.EndWith("\"saturday\",\"mon\",\"tue\"]"));
            Assert.That(Text(properties["plain"]!["anyOf"]![0]!["enum"]), Does.EndWith("\"saturday\"]"));
        }
    }

    [Test]
    public void Nullable_And_Required()
    {
        var schema = OptionsSchemaExporter.Export<Widget>("x");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(Text(schema["required"]), Is.EqualTo("""["size"]"""));
            Assert.That(Text(schema["properties"]!["any"]), Is.EqualTo("{}"));
            Assert.That(Text(schema["properties"]!["level"]!["anyOf"]!.AsArray().Last()), Is.EqualTo("""{"type":"null"}"""));
        }
    }

    // The condition lists the names, the aliases and the number of the value.
    [Test]
    public void RequiredWhen_IfThen()
    {
        var rule = OptionsSchemaExporter.Export<Widget>("x")["$defs"]!["Output"]!["allOf"]![0]!;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(Text(rule["if"]!["required"]), Is.EqualTo("""["kind"]"""));
            Assert.That(Text(rule["if"]!["properties"]!["kind"]), Is.EqualTo("""{"enum":["file",1]}"""));
            Assert.That(Text(rule["then"]), Is.EqualTo("""{"required":["path"],"properties":{"path":{"not":{"type":"null"}}}}"""));
        }
    }

    // The default of the decider meets the condition, so the condition applies to a document without the decider.
    [Test]
    public void RequiredWhen_DefaultDecider_DropsRequiredFromIf()
    {
        var condition = OptionsSchemaExporter.Export<DefaultDecider>("x")["allOf"]![0]!["if"]!.AsObject();

        Assert.That(condition.ContainsKey("required"), Is.False);
    }

    [Test]
    public void AnyOf_Rule()
    {
        Assert.That(
            Text(OptionsSchemaExporter.Export<Either>("x")["allOf"]),
            Is.EqualTo("""[{"anyOf":[{"required":["a"],"properties":{"a":{"not":{"type":"null"}}}},{"required":["b"],"properties":{"b":{"not":{"type":"null"}}}}]}]"""));
    }

    [Test]
    public void Rules_Keywords()
    {
        var properties = OptionsSchemaExporter.Export<Ruled>("x")["properties"]!;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(Text(properties["hash"]!["anyOf"]![0]!["allOf"]![1]), Is.EqualTo("""{"pattern":"^(?:[0-9a-f]+)$"}"""));
            Assert.That(Text(properties["size"]!["anyOf"]![0]!["allOf"]![1]), Is.EqualTo("""{"minimum":1,"maximum":10}"""));
            Assert.That(Text(properties["name"]!["anyOf"]![0]!["allOf"]![1]), Is.EqualTo("""{"minLength":1,"maxLength":4}"""));
            Assert.That(Text(properties["items"]!["allOf"]![1]), Is.EqualTo("""{"minItems":1}"""));
            Assert.That(Text(properties["items"]!["allOf"]![2]), Is.EqualTo("""{"maxItems":3}"""));
            Assert.That(Text(properties["title"]!["allOf"]![1]), Is.EqualTo("""{"not":{"type":"null"}}"""));
            Assert.That(Text(properties["title"]!["allOf"]![2]), Is.EqualTo("""{"pattern":"[^\\t-\\r ]"}"""));
        }
    }

    [Test]
    public void Rules_OnInnermostItems()
    {
        Assert.That(
            Text(OptionsSchemaExporter.Export<Ruled>("x")["properties"]!["hashes"]!["items"]!["allOf"]![1]),
            Is.EqualTo("""{"pattern":"^(?:[0-9a-f]+)$"}"""));
    }

    [Test]
    public void Rules_DoNotLeakToAnotherMemberOfTheSameType()
    {
        var properties = OptionsSchemaExporter.Export<Ruled>("x")["properties"]!;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(Text(properties["hashes"]!["items"]), Does.Contain("pattern"));
            Assert.That(Text(OptionsSchemaExporter.Export<Lists>("x")["properties"]!["names"]!["items"]), Is.EqualTo("""{"type":"string"}"""));
        }
    }

    // An enum key lists the names for an editor but takes any text, as an enum value does.
    [Test]
    public void PropertyNames_ForIntAndChoiceKeys()
    {
        var properties = OptionsSchemaExporter.Export<Keys>("x")["properties"]!;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(Text(properties["ports"]!["propertyNames"]), Is.EqualTo("""{"pattern":"^(?:[+-]?[0-9]+|-?0[xX][0-9a-fA-F]+)$"}"""));
            Assert.That(Text(properties["big"]!["propertyNames"]), Is.EqualTo("""{"pattern":"^(?:[0-9]+|0[xX][0-9a-fA-F]+)$"}"""));
            Assert.That(
                Text(properties["levels"]!["propertyNames"]),
                Is.EqualTo("""{"anyOf":[{"enum":["trace","debug","information","debug-game","info"]},{"type":"string"}]}"""));
            Assert.That(properties["settings"]!.AsObject().ContainsKey("propertyNames"), Is.False);
        }
    }

    [TestCase(typeof(Open))]
    [TestCase(typeof(Skipping))]
    public void Open_AdditionalPropertiesTrue(Type type)
    {
        Assert.That(Text(Export(type)["additionalProperties"]), Is.EqualTo("true"));
    }

    // A key that starts with a member and a colon is a colon key, so it can't be an unknown key.
    [Test]
    public void Open_KeysOfMembersWithAColon_AreTheListedColonKeys()
    {
        Assert.That(
            Text(OptionsSchemaExporter.Export<Open>("x")["propertyNames"]),
            Is.EqualTo("""{"anyOf":[{"not":{"pattern":"^(?:a|inner):"}},{"enum":["inner:a"]}]}"""));
    }

    // An untyped member takes any value, except `null` for a `JsonElement`.
    [Test]
    public void Untyped_TakesAnything()
    {
        var properties = OptionsSchemaExporter.Export<Untyped>("x")["properties"]!;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(Text(properties["value"]), Is.EqualTo("{}"));
            Assert.That(Text(properties["element"]), Is.EqualTo("""{"not":{"type":"null"}}"""));
            Assert.That(Text(properties["node"]), Is.EqualTo("{}"));
        }
    }

    // A node member only takes the kinds of its type. A member that can't be `null` doesn't take `null`.
    [Test]
    public void Untyped_NodeKindsAndNull()
    {
        var properties = OptionsSchemaExporter.Export<Nodes>("x")["properties"]!;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(Text(properties["obj"]), Is.EqualTo("""{"anyOf":[{"type":"object"},{"type":"null"}]}"""));
            Assert.That(Text(properties["arr"]), Is.EqualTo("""{"anyOf":[{"type":"array"},{"type":"null"}]}"""));
            Assert.That(Text(properties["val"]), Is.EqualTo("""{"anyOf":[{"type":["string","number","boolean"]},{"type":"null"}]}"""));
            Assert.That(Text(properties["items"]), Is.EqualTo("""{"type":"array","items":{"not":{"type":"null"}}}"""));
            Assert.That(Text(properties["mode"]), Is.EqualTo("""{"not":{"type":"null"}}"""));
        }
    }

    // The schema uses the patterns of the reader, so it's the same on every framework.
    [Test]
    public void Leaf_FormOfTheReader()
    {
        var properties = OptionsSchemaExporter.Export<Leaves>("x")["properties"]!;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(
                Text(properties["when"]),
                Is.EqualTo("""{"type":"string","pattern":"^(?:\\d{4}-\\d{2}-\\d{2}(?:T(?:[01]\\d|2[0-3]):\\d{2}(?::\\d{2}(?:\\.\\d+)?)?(?:Z|[+-]\\d{2}(?::\\d{2})?)?)?)$"}"""));
            Assert.That(
                Text(properties["id"]),
                Is.EqualTo("""{"type":"string","format":"uuid","pattern":"^(?:[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12})$"}"""));
            Assert.That(Text(properties["link"]), Is.EqualTo("""{"anyOf":[{"type":"string"},{"type":"null"}]}"""));
            Assert.That(
                Text(properties["span"]),
                Is.EqualTo("""{"type":"string","pattern":"^(?:-?(?:\\d+\\.)?\\d{2}:\\d{2}:\\d{2}(?:\\.\\d{1,7})?)$"}"""));
            Assert.That(
                Text(properties["bytes"]),
                Is.EqualTo("""{"anyOf":[{"type":"string","pattern":"^(?:(?:[A-Za-z0-9+/]{4})*(?:[A-Za-z0-9+/][AQgw]==|[A-Za-z0-9+/]{2}[AEIMQUYcgkosw048]=)?)$","contentEncoding":"base64"},{"type":"null"}]}"""));
            Assert.That(Text(properties["letter"]), Is.EqualTo("""{"type":"string","pattern":"^(?:[^\\uD800-\\uDFFF])$"}"""));
            Assert.That(Text(properties["converted"]), Is.EqualTo("{}"));
        }
    }

    [Test]
    public void NestedType_InDefsOnce()
    {
        var schema = OptionsSchemaExporter.Export<Widget>("x");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(schema["$defs"]!.AsObject().Select(static pair => pair.Key), Is.EqualTo(["Output", "Entry"]));
            Assert.That(Text(schema["properties"]!["versions"]!["items"]), Is.EqualTo("""{"$ref":"#/$defs/Entry"}"""));
            Assert.That(Text(schema["properties"]!["named"]!["additionalProperties"]), Is.EqualTo("""{"$ref":"#/$defs/Entry"}"""));
        }
    }

    [Test]
    public void TwoTypesOneName_GetNumbered()
    {
        Assert.That(
            OptionsSchemaExporter.Export<SameNames>("x")["$defs"]!.AsObject().Select(static pair => pair.Key),
            Is.EqualTo(["Section", "Section2"]));
    }

    [Test]
    public void RecursiveCollection_UsesDefs()
    {
        var schema = OptionsSchemaExporter.Export<HoldsSelfCollections>("x");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(Text(schema["properties"]!["items"]), Is.EqualTo("""{"anyOf":[{"$ref":"#/$defs/SelfItems"},{"type":"null"}]}"""));
            Assert.That(
                Text(schema["$defs"]!["SelfItems"]),
                Is.EqualTo("""{"type":"array","items":{"anyOf":[{"$ref":"#/$defs/SelfItems"},{"type":"null"}]}}"""));
            Assert.That(
                Text(schema["$defs"]!["SelfNodes"]),
                Is.EqualTo("""{"type":"object","additionalProperties":{"anyOf":[{"$ref":"#/$defs/SelfNodes"},{"type":"null"}]}}"""));
        }
    }

    [Test]
    public void Export_KeyOrder_IsDeclarationOrder()
    {
        var schema = OptionsSchemaExporter.Export<Ordered>("x");

        Assert.That(schema["properties"]!.AsObject().Select(static pair => pair.Key), Is.EqualTo(["$schema", "zeta", "alpha", "middle", "zeta:c"]));
    }

    [Test]
    public void RecursiveType_UsesDefs()
    {
        var schema = OptionsSchemaExporter.Export<Tree>("x");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(Text(schema["properties"]!["child"]!["anyOf"]![0]), Is.EqualTo("""{"$ref":"#/$defs/Tree"}"""));
            Assert.That(Text(schema["$defs"]!["Tree"]!["properties"]!["kids"]!["items"]), Is.EqualTo("""{"$ref":"#/$defs/Tree"}"""));
        }
    }

    [Test]
    public void ColonKeys_ListedPerObject()
    {
        var keys = OptionsSchemaExporter.Export<Widget>("x")["properties"]!.AsObject().Select(static pair => pair.Key);

        Assert.That(keys, Is.EqualTo(["$schema", "level", "size", "output", "versions", "named", "any", "output:kind", "output:path"]));
    }

    // The rest of a colon key follows the key pattern of the dictionary, which is any text but the empty string for a string or enum key.
    [Test]
    public void ColonKeys_DictionaryPattern()
    {
        var patterns = OptionsSchemaExporter.Export<Keys>("x")["patternProperties"]!.AsObject().Select(static pair => pair.Key);

        Assert.That(
            patterns,
            Does.Contain("^settings:[\\s\\S]+$").And.Contain("^levels:[\\s\\S]+$").And.Contain("^ports:(?:[+-]?[0-9]+|-?0[xX][0-9a-fA-F]+)$"));
    }

    // The rules of a section also apply to its colon keys.
    [Test]
    public void ColonKeys_LiftedRequired()
    {
        string rules = Text(OptionsSchemaExporter.Export<Widget>("x")["allOf"]);

        Assert.That(
            rules,
            Does.Contain("""{"if":{"not":{"propertyNames":{"not":{"pattern":"^output:"}}}},"then":{"allOf":[{"if":{"properties":{"output:kind":"""));
    }

    [Test]
    public void ColonKeys_ExclusiveWithTheSection()
    {
        string rules = Text(OptionsSchemaExporter.Export<Widget>("x")["allOf"]);

        Assert.That(rules, Does.Contain("""{"if":{"required":["output"]},"then":{"propertyNames":{"not":{"pattern":"^output:"}}}}"""));
    }

    // A colon key can't enter a type twice, because a recursive type would have endless keys.
    [Test]
    public void ColonKeys_RecursiveType_StopAtTheRepeat()
    {
        var keys = OptionsSchemaExporter.Export<Tree>("x")["properties"]!.AsObject().Select(static pair => pair.Key);

        Assert.That(keys, Is.EqualTo(["$schema", "name", "child", "kids", "child:name", "child:child", "child:kids"]));
    }

    [Test]
    public void Export_Twice_GivesEqualSeparateObjects()
    {
        var first = OptionsSchemaExporter.Export<Widget>("x");
        var second = OptionsSchemaExporter.Export<Widget>("x");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(second, Is.Not.SameAs(first));
            Assert.That(Text(second), Is.EqualTo(Text(first)));
        }
    }

    [Test]
    public void Export_NullTitle_Throws()
    {
        Assert.That(() => OptionsSchemaExporter.Export<Widget>(null!), Throws.ArgumentNullException);
    }

    // The properties stay, because an editor only completes those.
    [Test]
    public void Export_CaseInsensitive_KeepsPropertiesAndAddsAPatternPerKey()
    {
        var schema = OptionsSchemaExporter.Export<Widget>("x", OptionsProfiles.AnyCase.Settings);
        var patterns = schema["patternProperties"]!.AsObject();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(schema["properties"]!.AsObject().ContainsKey("size"), Is.True);
            Assert.That(Text(patterns["^[sS][iI][zZ][eE]$"]), Is.EqualTo("""{"$ref":"#/properties/size"}"""));
            Assert.That(patterns.Select(static pair => pair.Key), Has.None.Contains("[sS][cC][hH]"));
        }
    }

    // A pattern requires the key, because `required` only matches it exactly.
    [Test]
    public void Export_CaseInsensitiveRequired_TakesTheKeyInAnyCase()
    {
        var schema = OptionsSchemaExporter.Export<Widget>("x", OptionsProfiles.AnyCase.Settings);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(Accepts(schema, """{"SIZE":1}"""), Is.True);
            Assert.That(Accepts(schema, "{}"), Is.False);
            Assert.That(schema["required"], Is.Null);
        }
    }

    [Test]
    public void Export_CaseInsensitiveRequiredWhen_FiresForAnyCaseOfBothKeys()
    {
        var schema = OptionsSchemaExporter.Export<Widget>("x", OptionsProfiles.AnyCase.Settings);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(Accepts(schema, """{"size":1,"output":{"KIND":"file"}}"""), Is.False);
            Assert.That(Accepts(schema, """{"size":1,"output":{"KIND":"file","PATH":"p"}}"""), Is.True);
            Assert.That(Accepts(schema, """{"size":1,"OUTPUT:KIND":"file"}"""), Is.False);
            Assert.That(Accepts(schema, """{"size":1,"OUTPUT:KIND":"file","Output:Path":"p"}"""), Is.True);
        }
    }

    // Only the names of members match in any letter case, not the key of a dictionary.
    [Test]
    public void Export_CaseInsensitiveColonKeys_MatchTheMemberNamesWithoutCase()
    {
        var widget = OptionsSchemaExporter.Export<Widget>("x", OptionsProfiles.AnyCase.Settings);
        var keys = OptionsSchemaExporter.Export<Keys>("x", OptionsProfiles.AnyCase.Settings);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(Accepts(widget, """{"size":1,"OUTPUT:kind":"console"}"""), Is.True);
            Assert.That(Accepts(widget, """{"size":1,"output":{},"OUTPUT:kind":"console"}"""), Is.False);
            Assert.That(Accepts(keys, """{"SETTINGS:a":"x"}"""), Is.True);
            Assert.That(Accepts(keys, """{"PORTS:0x10":"x"}"""), Is.True);
            Assert.That(Accepts(keys, """{"PORTS:http":"x"}"""), Is.False);
        }
    }

    // The key needs escapes in the pattern and in the JSON pointer.
    [Test]
    public void Export_CaseInsensitiveKeyWithPatternAndPointerCharacters_Resolves()
    {
        var schema = OptionsSchemaExporter.Export<Escaped>("x", OptionsProfiles.AnyCase.Settings);
        var slashed = OptionsSchemaExporter.Export<Slashed>("x", OptionsProfiles.AnyCase.Settings);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(Accepts(schema, "{\"A.B$C D%EÉ\":1}"), Is.True);
            Assert.That(Accepts(schema, "{\"A.B$C D%EÉ\":\"x\"}"), Is.False);
            Assert.That(Accepts(schema, "{\"AXB$C D%EÉ\":1}"), Is.False);
            Assert.That(Text(slashed["patternProperties"]!["^[aA]/[bB]~[cC]$"]), Is.EqualTo("""{"$ref":"#/properties/a~1b~0c"}"""));
        }
    }

    // The frameworks match some non-ASCII letters differently, so the schema follows the framework that exports it.
    [TestCase("école")]
    [TestCase("ÉCOLE")]
    [TestCase("École")]
    [TestCase("σ")]
    [TestCase("Σ")]
    [TestCase("ς")]
    [TestCase("\U00010428")]
    [TestCase("\U00010400")]
    [TestCase("ſize")]
    public void Export_CaseInsensitiveKeyOutsideAscii_AgreesWithTheReaderOfTheSameFramework(string key)
    {
        var settings = OptionsProfiles.AnyCase.Settings;
        string json = "{" + JsonSerializer.Serialize(key) + ":1}";
        bool readerAccepts = OptionsReader.Read<Letters>(json, "a.jsonc", settings).IsOk;

        Assert.That(Accepts(OptionsSchemaExporter.Export<Letters>("x", settings), json), Is.EqualTo(readerAccepts));
    }

    [Test]
    public void Export_SkipUnmapped_AllowsAdditionalPropertiesWhereTheReaderDrops()
    {
        var widget = OptionsSchemaExporter.Export<Widget>("x", OptionsProfiles.Stj.Settings);
        var guarded = OptionsSchemaExporter.Export<Guarded>("x", OptionsProfiles.Stj.Settings);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(Text(widget["additionalProperties"]), Is.EqualTo("true"));
            Assert.That(Text(widget["$defs"]!["Output"]!["additionalProperties"]), Is.EqualTo("true"));
            Assert.That(Text(guarded["$defs"]!["Closed"]!["additionalProperties"]), Is.EqualTo("false"));
            Assert.That(Accepts(widget, """{"Size":1,"zz":1,"Output":{"zz":1}}"""), Is.True);
            Assert.That(Accepts(widget, """{"Size":1,"Output:zz":1}"""), Is.True);
            Assert.That(Accepts(widget, """{"Size":1,"Output:Kind:zz":1}"""), Is.False);
            Assert.That(Accepts(guarded, """{"Closed":{"zz":1}}"""), Is.False);
            Assert.That(Accepts(guarded, """{"Closed:zz":1}"""), Is.False);
        }
    }

    [TestCase(typeof(Widget), "default", "widget.schema.json")]
    [TestCase(typeof(Scalars), "default", "scalars.schema.json")]
    [TestCase(typeof(Widget), "anycase", "widget.schema.anycase.json")]
    [TestCase(typeof(Scalars), "anycase", "scalars.schema.anycase.json")]
    [TestCase(typeof(Widget), "stj", "widget.schema.stj.json")]
    [TestCase(typeof(Scalars), "stj", "scalars.schema.stj.json")]
    public void Export_Text_IsEqualOnBothFrameworks(Type type, string profileName, string file)
    {
        var profile = OptionsProfiles.All.Single(profile => profile.Name == profileName);
        string path = Path.Combine(TestContext.CurrentContext.TestDirectory, "expected", file);
        string expected = File.Exists(path) ? File.ReadAllText(path).Replace("\r\n", "\n", StringComparison.Ordinal) : "";
        string actual = Export(type, profile.Settings).ToJsonString(_indented).Replace("\r\n", "\n", StringComparison.Ordinal) + "\n";

        if (actual != expected)
        {
            File.WriteAllText(Path.Combine(TestContext.CurrentContext.WorkDirectory, file), actual);
        }

        Assert.That(actual, Is.EqualTo(expected));
    }

    private static JsonObject Export(Type type)
    {
        return Export(type, OptionsReaderSettings.Default);
    }

    private static JsonObject Export(Type type, OptionsReaderSettings settings)
    {
        return (JsonObject)typeof(OptionsSchemaExporter).GetMethods()
            .Single(static method => method.IsGenericMethodDefinition && method.GetParameters().Length == 2)
            .MakeGenericMethod(type)
            .Invoke(null, ["x", settings])!;
    }

    private static bool Accepts(JsonObject schema, string json)
    {
        using var document = JsonDocument.Parse(json);
        return JsonSchema.FromText(schema.ToJsonString()).Evaluate(document.RootElement, new EvaluationOptions()).IsValid;
    }

    private static string Text(JsonNode? node)
    {
        return node?.ToJsonString(_relaxed) ?? "null";
    }
}

#pragma warning disable CA1812 // The exporter reads these types.

file sealed class Defaults
{
    public int Size { get; set; } = 64;

    public double Ratio { get; set; } = 0.5;

    public string Name { get; set; } = "main";

    public bool Enabled { get; set; } = true;

    public Mode Mode { get; set; } = Mode.DebugGame;

    public string? Missing { get; set; }

    public Sinks Sinks { get; set; } = Sinks.File;

    public double NotANumber { get; set; } = double.NaN;

    public double Infinite { get; set; } = double.PositiveInfinity;

    public float Single { get; set; } = 0.1f;

    public string Broken { get; set; } = "a\ud800";
}

file sealed class SameNames
{
    public Section First { get; set; } = new();

    public Other.Section Second { get; set; } = new();
}

// A file-local type has a prefix in its metadata name, which the schema has to leave out.
file sealed class Section
{
    public string? C { get; set; }
}

file sealed class SelfItems : List<SelfItems>;

file sealed class SelfNodes : Dictionary<string, SelfNodes>;

file sealed class HoldsSelfCollections
{
    public SelfItems? Items { get; set; }

    public SelfNodes Nodes { get; set; } = [];
}

file sealed class Ordered
{
    public Section Zeta { get; set; } = new();

    public int Alpha { get; set; }

    public int Middle { get; set; }
}

file static class Other
{
    internal sealed class Section
    {
        public string? B { get; set; }
    }
}

file sealed class Escaped
{
    [JsonPropertyName("a.b$c d%eé")]
    public int Value { get; set; }
}

file sealed class Slashed
{
    [JsonPropertyName("a/b~c")]
    public int Value { get; set; }
}

// Has a letter with an accent, a sigma with 2 small forms and a letter outside the Basic Multilingual Plane.
file sealed class Letters
{
    [JsonPropertyName("école")]
    public int? School { get; set; }

    [JsonPropertyName("σ")]
    public int? Sigma { get; set; }

    [JsonPropertyName("\U00010428")]
    public int? Deseret { get; set; }

    public int? Size { get; set; }
}
