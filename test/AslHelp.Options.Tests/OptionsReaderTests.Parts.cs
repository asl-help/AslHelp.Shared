using AslHelp.Options.Errors;
using Json.Schema;
using NUnit.Framework;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace AslHelp.Options.Tests;

public partial class OptionsReaderTests
{
    private static readonly Type[] _partTypes = [typeof(PluginPart), typeof(EnginePart)];

    // Each type takes the root keys it declares, and the values come back in the order of the types.
    [Test]
    public void Parts_EachTypeGetsItsKeys()
    {
        var values = ReadParts("""{"level":"debug","engine":"unreal","depth":3}""").Unwrap();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(((PluginPart)values[0]).Level, Is.EqualTo(Mode.Debug));
            Assert.That(((EnginePart)values[1]).Engine, Is.EqualTo("unreal"));
            Assert.That(((EnginePart)values[1]).Depth, Is.EqualTo(3));
        }
    }

    // A second load of an assembly has types of its own with the same names, and each load binds its own types,
    // as in a plugin host that loads a plugin from bytes again.
    [Test]
    public void Parts_SameTypeNamesFromTwoLoads_BindTheirOwnTypes()
    {
        byte[] image = File.ReadAllBytes(typeof(OptionsReaderTests).Assembly.Location);

        foreach (var assembly in new[] { Assembly.Load(image), Assembly.Load(image) })
        {
            Type[] types = [assembly.GetType(typeof(Log).FullName!)!, assembly.GetType(typeof(Section).FullName!)!];
            var values = OptionsReader.Read(types, OptionsSource.Json("""{"path":"p","a":1}""", "a.jsonc")).Unwrap();

            Assert.That(values.Select(static value => value.GetType()), Is.EqualTo(types));
        }
    }

    // A root key no type declares lists the keys of every type.
    [Test]
    public void Parts_UnknownKey_ListsAllKeys()
    {
        Assert.That(
            ReadParts("""{"zz":1,"engine":"x"}""", "").UnwrapErr().Message,
            Is.EqualTo("'zz' isn't an option. Options: level, files, engine, depth."));
    }

    // The errors of every type come in document order.
    [Test]
    public void Parts_ErrorsOfAllTypes_InDocumentOrder()
    {
        var errors = (OptionsErrors)ReadParts("""{"depth":"x","level":"verbose"}""").UnwrapErr();

        Assert.That(
            errors.Errors.Select(static error => (error.Kind, error.Path)),
            Is.EqualTo(
            [
                (OptionsErrorKind.InvalidNumber, "depth"),
                (OptionsErrorKind.UnknownChoice, "level"),
                (OptionsErrorKind.MissingRequired, "engine"),
            ]));
    }

    // When 1 type fails, the read has no values.
    [Test]
    public void Parts_OneFails_NoValues()
    {
        Assert.That(ReadParts("""{"level":"debug"}""").IsOk, Is.False);
    }

    // The root takes $schema.
    [Test]
    public void Parts_SchemaKeyAccepted()
    {
        Assert.That(ReadParts("""{"$schema":"x","engine":"unity"}""").IsOk, Is.True);
    }

    // A colon key reaches into a section of either type.
    [Test]
    public void Parts_ColonKeyIntoEitherType()
    {
        var values = ReadParts("""{"engine":"x","files:main":"a.log","depth":1}""").Unwrap();

        Assert.That(((PluginPart)values[0]).Files["main"], Is.EqualTo("a.log"));
    }

    // A document that sets only the required keys binds the defaults of the rest.
    [Test]
    public void Parts_EmptyDocument_BindsDefaults()
    {
        var values = ReadParts("""{"engine":"x"}""").Unwrap();

        Assert.That((((PluginPart)values[0]).Level, ((EnginePart)values[1]).Depth), Is.EqualTo((Mode.Information, 1)));
    }

    // An object source of 1 of the types adds its set members.
    [Test]
    public void Parts_ObjectSourceOfOneType()
    {
        var values = OptionsReader.Read(
            _partTypes,
            OptionsSource.Json("""{"engine":"x"}""", "a"),
            OptionsSource.Object(new EnginePart { Engine = "y" }, "b")).Unwrap();

        Assert.That(((EnginePart)values[1]).Engine, Is.EqualTo("y"));
    }

    // The schema of several types has the union of their properties, and agrees with the reader.
    [Test]
    public void Export_Parts_UnionOfProperties()
    {
        var schema = OptionsSchemaExporter.Export(_partTypes, "Parts");
        var validator = JsonSchema.FromText(schema.ToJsonString());

        bool accepts(string json)
        {
            using var document = JsonDocument.Parse(json);
            return validator.Evaluate(document.RootElement, new EvaluationOptions()).IsValid;
        }

        using (Assert.EnterMultipleScope())
        {
            Assert.That(
                schema["properties"]!.AsObject().Select(static pair => pair.Key),
                Is.EqualTo(["$schema", "level", "files", "engine", "depth"]));
            Assert.That(accepts("""{"engine":"x","level":"DEBUG","files:a":"b"}"""), Is.True);
            Assert.That(accepts("""{"level":"debug"}"""), Is.False);
            Assert.That(accepts("""{"engine":"x","zz":1}"""), Is.False);
        }
    }

    // Types that can't share the root object are refused at the first read and export.
    [TestCase(typeof(PluginPart), typeof(SharesLevel), "SharesLevel.Level: the key 'level' is also a key of PluginPart.")]
    [TestCase(typeof(PluginPart), typeof(Open), "Open: a type of a read of several types can't have a [JsonExtensionData] member.")]
    [TestCase(typeof(PluginPart), typeof(List<int>), "List<int>: a type of a read of several types has to be an object.")]
    [TestCase(typeof(PluginPart), typeof(PluginPart), "PluginPart: the read lists the type more than once.")]
    public void Parts_InvalidTypes_Throw(Type first, Type second, string message)
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(
                () => OptionsReader.Read([first, second], OptionsSource.Json("{}", "a")),
                Throws.InvalidOperationException.With.Message.EqualTo(message));
            Assert.That(() => OptionsSchemaExporter.Export([first, second], "x"), Throws.InvalidOperationException.With.Message.EqualTo(message));
        }
    }

    // A type that drops unknown keys can share the root with a type that refuses them.
    [Test]
    public void Parts_TypeMarkedSkip_IsAccepted()
    {
        Type[] types = [typeof(SkippingPart), typeof(EnginePart)];
        var values = OptionsReader.Read(types, OptionsSource.Json("""{"a":1,"engine":"x"}""", "a")).Unwrap();
        var error = ((OptionsErrors)OptionsReader.Read(types, OptionsSource.Json("""{"zz":1,"engine":"x"}""", "a")).UnwrapErr()).Errors.Single();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(((SkippingPart)values[0]).A, Is.EqualTo(1));
            Assert.That((error.Kind, error.Path), Is.EqualTo((OptionsErrorKind.UnknownKey, "zz")));
        }
    }

    // The reader and the schema both drop an unknown root key when every type drops unknown keys.
    [Test]
    public void Parts_EveryPartDrops_DropsAnUnknownRootKey()
    {
        var settings = OptionsProfiles.Stj.Settings;
        var values = OptionsReader.Read(settings, _partTypes, OptionsSource.Json("""{"zz":1,"Engine":"x"}""", "a")).Unwrap();
        var schema = OptionsSchemaExporter.Export(_partTypes, "Parts", settings);
        using var document = JsonDocument.Parse("""{"zz":1,"Engine":"x"}""");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(((EnginePart)values[1]).Engine, Is.EqualTo("x"));
            Assert.That(JsonSchema.FromText(schema.ToJsonString()).Evaluate(document.RootElement, new EvaluationOptions()).IsValid, Is.True);
        }
    }

    // The reader and the schema both refuse an unknown root key when 1 type refuses unknown keys.
    [Test]
    public void Parts_OnePartDisallows_ReturnsUnknownKey()
    {
        var settings = OptionsProfiles.Stj.Settings;
        Type[] types = [typeof(EnginePart), typeof(Closed)];
        var source = OptionsSource.Json("""{"zz":1,"Engine":"x"}""", "a");
        var error = ((OptionsErrors)OptionsReader.Read(settings, types, source).UnwrapErr()).Errors.Single();
        var schema = OptionsSchemaExporter.Export(types, "Parts", settings);

        using (Assert.EnterMultipleScope())
        {
            Assert.That((error.Kind, error.Path), Is.EqualTo((OptionsErrorKind.UnknownKey, "zz")));
            Assert.That(schema["additionalProperties"]!.GetValue<bool>(), Is.False);
        }
    }

    // 2 types can't declare root keys that only differ in letter case when keys match in any letter case.
    [Test]
    public void Parts_CaseInsensitiveKeysThatDifferOnlyInCase_Throw()
    {
        Type[] types = [typeof(PluginPart), typeof(LoudLevel)];

        using (Assert.EnterMultipleScope())
        {
            Assert.That(OptionsReader.Read(types, OptionsSource.Json("""{"level":"debug","LEVEL":1}""", "a")).IsOk, Is.True);
            Assert.That(
                () => OptionsReader.Read(OptionsProfiles.AnyCase.Settings, types, OptionsSource.Json("{}", "a")),
                Throws.InvalidOperationException.With.Message.EqualTo("LoudLevel.Loud: the key 'LEVEL' is also a key of PluginPart."));
        }
    }

    // The list of types is checked.
    [Test]
    public void Parts_EmptyOrNullTypes_Throw()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(() => OptionsReader.Read([], OptionsSource.Json("{}", "a")), Throws.ArgumentException);
            Assert.That(() => OptionsReader.Read([typeof(PluginPart), null!], OptionsSource.Json("{}", "a")), Throws.ArgumentException);
            Assert.That(() => OptionsReader.Read(null!, OptionsSource.Json("{}", "a")), Throws.ArgumentNullException);
        }
    }

    private static Result<IReadOnlyList<object>> ReadParts(string json, string origin = "case.jsonc")
    {
        return OptionsReader.Read(_partTypes, OptionsSource.Json(json, origin));
    }
}

internal sealed class PluginPart
{
    public Mode Level { get; set; } = Mode.Information;

    public Dictionary<string, string> Files { get; set; } = [];
}

internal sealed class EnginePart
{
    [JsonRequired]
    public string? Engine { get; set; }

    public int? Depth { get; set; } = 1;
}

internal sealed class SharesLevel
{
    public Mode Level { get; set; }
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Skip)]
internal sealed class SkippingPart
{
    public int A { get; set; }
}

internal sealed class LoudLevel
{
    [JsonPropertyName("LEVEL")]
    public int Loud { get; set; }
}
