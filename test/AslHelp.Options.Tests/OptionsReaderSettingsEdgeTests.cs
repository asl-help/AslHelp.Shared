using AslHelp.Options.Errors;
using Json.Schema;
using NUnit.Framework;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;

namespace AslHelp.Options.Tests;

[TestFixture]
public class OptionsReaderSettingsEdgeTests
{
    // Nests deeper than the checks can recurse on a stack of 256 KB.
    private const int StackDepth = 10_000;

    // Nests an escape 300 levels deep, past the 256 levels that the reader parses text with.
    private static readonly string _deepEscape = "{\"value\":" + new string('[', 299) + "\"\\u00e9\"" + new string(']', 299) + "}";

    private static readonly OptionsReaderSettings _depthMax = WithMaxDepth(int.MaxValue);

    private static readonly OptionsReaderSettings _depthOne = WithMaxDepth(1);

    [Test]
    public void Read_MaxDepthOfIntMaxValue_ReadsDeepTextAsSystemTextJson()
    {
        string json = Nested(300);

        Assert.That(OptionsReader.Read<Untyped>(json, "a.jsonc", _depthMax).IsOk, Is.EqualTo(Deserializes<Untyped>(json, _depthMax.Json)).And.True);
    }

    [Test]
    public void Read_MaxDepthOf2000AndAValue1500LevelsDeep_ReadsAsSystemTextJson()
    {
        string json = Nested(1500);
        var settings = WithMaxDepth(2000);

        Assert.That(OptionsReader.Read<Untyped>(json, "a.jsonc", settings).IsOk, Is.EqualTo(Deserializes<Untyped>(json, settings.Json)).And.True);
    }

    // Only the stack of the thread limits the depth here, because `MaxDepth` allows any depth.
    [Test]
    public void Read_MaxDepthOfIntMaxValueAndAValuePastTheStack_ReturnsTooDeep()
    {
        string json = Nested(StackDepth);

        var kinds = OnThread(() => ((OptionsErrors)OptionsReader.Read<Untyped>(json, "a.jsonc", _depthMax).UnwrapErr()).Errors.Select(static error => error.Kind));

        Assert.That(kinds, Is.EqualTo([OptionsErrorKind.TooDeep]));
    }

    // Only the stack of the thread limits the depth of the object here.
    [Test]
    public void Read_MaxDepthOfIntMaxValueAndAnObjectPastTheStack_ReturnsTooDeep()
    {
        Node root = new();

        for (int i = 0; i < StackDepth; i++)
        {
            root = new() { Next = root };
        }

        var kinds = OnThread(() => ((OptionsErrors)OptionsReader.Read<Node>(_depthMax, OptionsSource.Object(root, "o")).UnwrapErr()).Errors
            .Select(static error => error.Kind));

        Assert.That(kinds, Is.EqualTo([OptionsErrorKind.TooDeep]));
    }

    [Test]
    public void Read_MaxDepthOfIntMaxValueAndBrokenText_ReturnsSyntax()
    {
        var error = ((OptionsErrors)OptionsReader.Read<Untyped>("{\"value\":[1,}", "a.jsonc", _depthMax).UnwrapErr()).Errors.Single();

        Assert.That((error.Kind, error.Line, error.Column), Is.EqualTo((OptionsErrorKind.Syntax, (int?)1, (int?)13)));
    }

    // A caller can parse an element that nests deeper than the reader parses text.
    [Test]
    public void Read_ElementPastTheReaderDepthWithAnEscape_ReturnsTooDeep()
    {
        using var document = JsonDocument.Parse(_deepEscape, new JsonDocumentOptions { MaxDepth = 1000 });

        var errors = ((OptionsErrors)OptionsReader.Read<Untyped>(document.RootElement, "a").UnwrapErr()).Errors;

        Assert.That(errors.Select(static error => error.Kind), Is.EqualTo([OptionsErrorKind.TooDeep]));
    }

    // An element in an object source has the same limit.
    [Test]
    public void Read_ObjectSourceWithAnElementPastTheReaderDepth_ReturnsTooDeep()
    {
        using var document = JsonDocument.Parse(_deepEscape, new JsonDocumentOptions { MaxDepth = 1000 });

        var errors = ((OptionsErrors)OptionsReader.Read<ElementHolder>(OptionsSource.Object(new ElementHolder { Any = document.RootElement }, "o"))
            .UnwrapErr()).Errors;

        Assert.That(errors.Select(static error => (error.Kind, error.Path)), Is.EqualTo([(OptionsErrorKind.TooDeep, "any")]));
    }

    // A colon key counts its section as a level, like a section that is spelled out.
    [Test]
    public void Read_MaxDepthOneAndAColonKeyIntoASection_ReturnsTooDeep()
    {
        OptionsSource[] sources =
        [
            OptionsSource.Json("""{"size":1,"output:kind":"file","output:path":"p"}""", "a.jsonc"),
            OptionsSource.Text([new("size", "1"), new("output:kind", "file"), new("output:path", "p")], "command line"),
        ];

        using (Assert.EnterMultipleScope())
        {
            Assert.That(Deserializes<Widget>("""{"size":1,"output":{"kind":"file","path":"p"}}""", _depthOne.Json), Is.False);
            Assert.That(OptionsReader.Read<Widget>("""{"size":1}""", "a.jsonc", _depthOne).IsOk, Is.True);

            foreach (var source in sources)
            {
                var errors = ((OptionsErrors)OptionsReader.Read<Widget>(_depthOne, source).UnwrapErr()).Errors;
                Assert.That(errors.Select(static error => (error.Kind, error.Path)), Is.EqualTo([(OptionsErrorKind.TooDeep, "output")]));
            }
        }
    }

    [TestCase("""{"Inner::x":1}""", true)]
    [TestCase("""{"Inner:x":1}""", true)]
    [TestCase("""{"Inner:":1}""", false)]
    public void Export_SkipUnmappedSectionWithoutMembers_AgreesWithTheReader(string json, bool reads)
    {
        var settings = OptionsProfiles.Stj.Settings;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(OptionsReader.Read<Holder>(json, "a.json", settings).IsOk, Is.EqualTo(reads));
            Assert.That(Accepts(OptionsSchemaExporter.Export<Holder>("x", settings), json), Is.EqualTo(reads));
        }
    }

    // The schema of a nullable root moves into an `anyOf`, so a reference to a member has to point there.
    [TestCase("""{"X":1}""", true)]
    [TestCase("""{"X":"a"}""", false)]
    [TestCase("""{"x":1,"Y":2}""", true)]
    [TestCase("null", true)]
    public void Export_NullableRootUnderAnyCase_AgreesWithTheReader(string json, bool reads)
    {
        var settings = OptionsProfiles.AnyCase.Settings;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(OptionsReader.Read<Point?>(json, "a.jsonc", settings).IsOk, Is.EqualTo(reads));
            Assert.That(Accepts(OptionsSchemaExporter.Export<Point?>("x", settings), json), Is.EqualTo(reads));
        }
    }

    [TestCase("""{"COUNT":1}""", true)]
    [TestCase("""{"count":1,"NAME":"a"}""", true)]
    [TestCase("""{"Name":"a"}""", false)]
    [TestCase("""{"Count":"a"}""", false)]
    public void Export_SeveralTypesUnderAnyCase_AgreesWithTheReader(string json, bool reads)
    {
        var settings = OptionsProfiles.AnyCase.Settings;
        Type[] types = [typeof(Counted), typeof(Labeled)];

        using (Assert.EnterMultipleScope())
        {
            Assert.That(OptionsReader.Read(settings, types, OptionsSource.Json(json, "a.jsonc")).IsOk, Is.EqualTo(reads));
            Assert.That(Accepts(OptionsSchemaExporter.Export(types, "x", settings), json), Is.EqualTo(reads));
        }
    }

    [Test]
    public void Read_TextPairsUnderPlainOptions_FollowTheSettings()
    {
        var holder = OptionsReader.Read<Holder>(
            OptionsProfiles.Stj.Settings,
            OptionsSource.Text([new("nope", "1"), new("Count", "2")], "command line"));
        var error = ((OptionsErrors)OptionsReader.Read<Untyped>(
            OptionsProfiles.Strict.Settings,
            OptionsSource.Text([new("Value", "[1 /* c */]")], "command line")).UnwrapErr()).Errors.Single();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(holder.Unwrap().Count, Is.EqualTo(2));
            Assert.That((error.Kind, error.Path), Is.EqualTo((OptionsErrorKind.Syntax, "Value")));
        }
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

    // Counts the root object as a level.
    private static string Nested(int levels)
    {
        return "{\"value\":" + new string('[', levels - 1) + "1" + new string(']', levels - 1) + "}";
    }

    // Uses a stack of 256 KB, so the read runs out of stack at a similar depth on every machine.
    private static OptionsErrorKind[] OnThread(Func<IEnumerable<OptionsErrorKind>> read)
    {
        OptionsErrorKind[] kinds = [];
        Thread thread = new(() => kinds = [.. read()], 256 * 1024);

        thread.Start();
        thread.Join();
        return kinds;
    }

    private static OptionsReaderSettings WithMaxDepth(int maxDepth)
    {
        return new(new JsonSerializerOptions(OptionsReaderSettings.Default.Json) { MaxDepth = maxDepth });
    }
}

file sealed class Counted
{
    public required int Count { get; set; }
}

file sealed class ElementHolder
{
    public JsonElement? Any { get; set; }
}

file sealed class Holder
{
    public int Count { get; set; }

    public Nothing Inner { get; set; } = new();
}

file sealed class Labeled
{
    public string? Name { get; set; }
}

file sealed class Node
{
    public Node? Next { get; set; }
}

file sealed class Nothing
{
}
