using AslHelp.Options.Errors;
using NUnit.Framework;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace AslHelp.Options.Tests;

[TestFixture]
public class OptionsReaderRepeatedKeyTests
{
    // Repeats the key so often that comparing each occurrence with every earlier occurrence would take seconds.
    private const int ManyRepeats = 20_000;

    public static IEnumerable<TestCaseData> RepeatedKeyCases
    {
        get
        {
            string[] documents =
            [
                """{"Parts":{"a":{"Kind":1,"Path":"p"},"a":{"Kind":2}}}""",
                """{"Parts":{"a":{"Path":"p"},"a":{"Kind":2}}}""",
                """{"Parts":{"a":{"Kind":1},"a":{"Kind":"x"}}}""",
                """{"Grid":{"a":{"x":1},"a":{"y":2}}}""",
                """{"Grid":{"a":{"x":1,"x":2}}}""",
                """{"List":[{"Kind":1,"Kind":2}]}""",
                """{"List":[{"Kind":1}],"List":[{"Kind":2},{"Kind":3}]}""",
                """{"Part":{"Path":"p"},"Part":{"Kind":1}}""",
                """{"Part":{"Kind":1},"Part":{"Path":"p"}}""",
                """{"Part":{"Kind":1},"Part":null}""",
                """{"Part":null,"Part":{"Kind":1}}""",
                """{"Part":{"Kind":1,"Path":"p"},"Part":{"Kind":2}}""",
                """{"Text":null,"Text":"a"}""",
                """{"Text":"a","Text":null}""",
                """{"Maybe":null,"Maybe":1}""",
                """{"Maybe":1,"Maybe":null}""",
                """{"Raw":{"a":1,"a":2}}""",
                """{"Raw":[{"a":1,"a":2}]}""",
                """{"Raw":1,"Raw":{"a":1}}""",
                """{"Node":{"a":{"b":1,"b":2}}}""",
                """{"Counts":{"\u00e9":1,"\u00E9":2}}""",
                """{"Counts":{"\u00e9":1,"e\u0301":2}}""",
                "{\"Counts\":{\"\\u00e9\":1,\"\u00e9\":2}}",
                "{\"Te\\u0078t\":\"a\",\"Text\":\"b\"}",
                """{"Kept":{"A":1},"Kept":{"B":2}}""",
                """{"Kept":{"A":1},"Kept":{"A":"x"}}""",
                """{"Kept":{"A":1},"Kept":null,"Kept":{"B":2}}""",
                """{"Kept":{"A":"x"},"Kept":null}""",
                """{"Kept":{"A":"x"},"Kept":null,"Kept":{"B":2}}""",
                """{"Filled":{"x":1},"Filled":{"y":2}}""",
                """{"Filled":{"x":1},"Filled":{"x":2}}""",
                """{"Filled":{"x":"bad"},"Filled":null}""",
                """{"Numbers":[2],"Numbers":[3]}""",
                """{"Numbers":["x"],"Numbers":[3]}""",
                """{"Numbers":[2],"Numbers":null,"Numbers":[3]}""",
                """{"Numbers":[2],"Numbers":null}""",
                """{"Prefers":{"Kept":{"A":1},"Kept":{"B":2}}}""",
                """{"Prefers":{"Numbers":[2],"Numbers":[3]}}""",
                """{"Prefers":{"Values":[2],"Values":[3]}}""",
                """{"Prefers":{"Point":{"A":1},"Point":{"B":2}}}""",
            ];

            foreach (string json in documents)
            {
                foreach (bool allowsRepeats in (bool[])[true, false])
                {
                    foreach (bool anyCase in (bool[])[false, true])
                    {
                        yield return new TestCaseData(json, allowsRepeats, anyCase);
                    }
                }
            }
        }
    }

    [TestCaseSource(nameof(RepeatedKeyCases))]
    public void Read_RepeatedKey_AgreesWithSystemTextJson(string json, bool allowsRepeats, bool anyCase)
    {
        JsonSerializerOptions options = new()
        {
            AllowDuplicateProperties = allowsRepeats,
            PropertyNameCaseInsensitive = anyCase,
            RespectNullableAnnotations = true,
        };
        OptionsReaderSettings settings = new(options);

        var (value, errors) = TypedReader.Read(typeof(Holder), json, settings);
        string? bound = errors is null ? JsonSerializer.Serialize(value, typeof(Holder), settings.Json) : null;

        Assert.That(bound, Is.EqualTo(Rebind(json, settings.Json)), errors?.Message);
    }

    // An override replaces every occurrence of the key, so the base value that nests too deep isn't checked.
    [Test]
    public void Layers_ExtensionDataKeyTwiceInBase_ReplacedByOverride_NoneIsChecked()
    {
        OptionsReaderSettings settings = new(new JsonSerializerOptions(OptionsReaderSettings.Default.Json) { MaxDepth = 4 });
        string deep = "{\"zz\":[[[[[1]]]]],\"zz\":1}";

        var open = Layered<Open>(settings, deep, """{"zz":2}""").Unwrap();

        Assert.That(open.Rest["zz"].GetInt32(), Is.EqualTo(2));
    }

    // A repeated key belongs to its source, and the same key in 2 sources isn't a repeated key.
    [Test]
    public void Layers_ExtensionDataKeyTwice_Refused_IsADuplicateOfItsSource()
    {
        var settings = OptionsProfiles.Strict.Settings;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(
                OriginsOf(Layered<Open>(settings, """{"zz":1,"zz":2}""", """{"zz":3}""")),
                Is.EqualTo([(OptionsErrorKind.DuplicateKey, "source0")]));
            Assert.That(
                OriginsOf(Layered<Open>(settings, """{"zz":1}""", """{"zz":2,"zz":3}""")),
                Is.EqualTo([(OptionsErrorKind.DuplicateKey, "source1")]));
            Assert.That(Layered<Open>(settings, """{"zz":1}""", """{"zz":2}""").Unwrap().Rest["zz"].GetInt32(), Is.EqualTo(2));
        }
    }

    [Test]
    public void Read_ColonKeyTwiceIntoADictionary_ChecksBothAndTakesTheLast()
    {
        var strict = OptionsProfiles.Strict.Settings;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(
                PathsOf(OptionsReader.Read<Lists>("""{"counts:a":"x","counts:a":1}""", "a.jsonc")),
                Is.EqualTo([(OptionsErrorKind.InvalidNumber, "counts.a")]));
            Assert.That(OptionsReader.Read<Lists>("""{"counts:a":1,"counts:a":2}""", "a.jsonc").Unwrap().Counts["a"], Is.EqualTo(2));
            Assert.That(
                PathsOf(OptionsReader.Read<Lists>("""{"Counts:a":1,"Counts:a":2}""", "a.jsonc", strict)),
                Is.EqualTo([(OptionsErrorKind.DuplicateKey, "Counts.a")]));
        }
    }

    [Test]
    public void Read_ColonKeyTwiceIntoASection_ChecksBothAndTakesTheLast()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(
                PathsOf(OptionsReader.Read<Widget>("""{"size":1,"output:kind":"bogus","output:kind":"console"}""", "a.jsonc")),
                Is.EqualTo([(OptionsErrorKind.UnknownChoice, "output.kind")]));
            Assert.That(
                OptionsReader.Read<Widget>("""{"size":1,"output:kind":"file","output:path":"p","output:kind":"console"}""", "a.jsonc")
                    .Unwrap().Output.Kind,
                Is.EqualTo(OutputKind.Console));
        }
    }

    // The section and the colon key conflict, even if repeated keys are allowed.
    [TestCase("""{"size":1,"output":{"kind":"console"},"output":{"kind":"console"},"output:path":"p"}""")]
    [TestCase("""{"size":1,"output":{"kind":"console"},"output:path":"p","output":{"kind":"console"}}""")]
    public void Read_SectionTwiceAndAColonKeyIn1Source_IsAConflict(string json)
    {
        Assert.That(PathsOf(OptionsReader.Read<Widget>(json, "a.jsonc")), Is.EqualTo([(OptionsErrorKind.ColonKeyConflict, "output")]));
    }

    [TestCase("""{"child":{"name":"b"},"child":{"kids":[]}}""")]
    [TestCase("""{"child":null,"child":{"kids":[]}}""")]
    public void Layers_SectionTwiceInOverride_OnlyTheLastMergesWithTheBase(string overrideJson)
    {
        var child = Layered<Tree>(OptionsReaderSettings.Default, """{"child":{"name":"a"}}""", overrideJson).Unwrap().Child;

        Assert.That(child?.Name, Is.EqualTo("a"));
    }

    [Test]
    public void Layers_DictionaryEntryTwiceInBase_IsCheckedUnlessTheOverrideSetsIt()
    {
        var settings = OptionsReaderSettings.Default;
        var kept = Layered<Lists>(settings, """{"counts":{"a":"x","a":1}}""", """{"counts":{"b":2}}""");
        var replaced = Layered<Lists>(settings, """{"counts":{"a":"x","a":1}}""", """{"counts":{"a":2,"a":3}}""").Unwrap();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(OriginsOf(kept), Is.EqualTo([(OptionsErrorKind.InvalidNumber, "source0")]));
            Assert.That(replaced.Counts["a"], Is.EqualTo(3));
        }
    }

    [Test]
    public void Read_SchemaKeyTwice_ChecksEachOccurrence()
    {
        var strict = OptionsProfiles.Strict.Settings;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(
                PathsOf(OptionsReader.Read<Lists>("""{"$schema":1,"$schema":"b"}""", "a.jsonc")),
                Is.EqualTo([(OptionsErrorKind.TypeMismatch, "$schema")]));
            Assert.That(Layered<Lists>(strict, """{"$schema":"a"}""", """{"$schema":"b"}""").IsOk, Is.True);
        }
    }

    [Test]
    public void Read_TextKeyTwiceIn2Cases_TakesTheLastOrIsADuplicate()
    {
        var anyCase = OptionsProfiles.AnyCase.Settings;
        OptionsReaderSettings strictAnyCase = new(new JsonSerializerOptions(JsonSerializerOptions.Strict) { PropertyNameCaseInsensitive = true });
        var source = OptionsSource.Text([new("Output", "a"), new("OUTPUT", "b")], "command line");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(OptionsReader.Read<Tool>(anyCase, source).Unwrap().Output, Is.EqualTo("b"));
            Assert.That(PathsOf(OptionsReader.Read<Tool>(strictAnyCase, source)), Is.EqualTo([(OptionsErrorKind.DuplicateKey, "Output")]));
        }
    }

    [Test]
    public void Read_KeyRepeatedManyTimes_TakesTheLast()
    {
        var lists = OptionsReader.Read<Lists>(Repeated("{\"counts\":{", "\"a\":", "}}"), "a.jsonc").Unwrap();
        var widget = OptionsReader.Read<Widget>(Repeated("{", "\"size\":", "}"), "a.jsonc").Unwrap();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(lists.Counts["a"], Is.EqualTo(ManyRepeats - 1));
            Assert.That(widget.Size, Is.EqualTo(ManyRepeats - 1));
        }
    }

    // Each occurrence fills the same object, so the keys of both occurrences stay.
    [Test]
    public void Read_GetterOnlyMemberTwice_MergesBothOccurrences()
    {
        var getters = OptionsReader.Read<GetterHolder>("""{"got":{"a":1},"got":{"b":2},"map":{"x":1},"map":{"y":2}}""", "a.jsonc").Unwrap();

        using (Assert.EnterMultipleScope())
        {
            Assert.That((getters.Got.A, getters.Got.B), Is.EqualTo((1, 2)));
            Assert.That(getters.Map.Keys, Is.EquivalentTo(["x", "y"]));
        }
    }

    private static Result<T> Layered<T>(OptionsReaderSettings settings, params string[] documents)
    {
        var sources = documents.Select(static (json, i) => OptionsSource.Json(json, $"source{i}")).ToArray();
        return OptionsReader.Read<T>(settings, sources[0], [.. sources.Skip(1)]);
    }

    private static (OptionsErrorKind Kind, string? Origin)[] OriginsOf<T>(Result<T> result)
    {
        return [.. ((OptionsErrors)result.UnwrapErr()).Errors.Select(static error => (error.Kind, error.Origin))];
    }

    private static (OptionsErrorKind Kind, string Path)[] PathsOf<T>(Result<T> result)
    {
        return [.. ((OptionsErrors)result.UnwrapErr()).Errors.Select(static error => (error.Kind, error.Path))];
    }

    // Returns `null` when System.Text.Json fails to read the document. A `JsonNode` throws an `ArgumentException` for a repeated key.
    private static string? Rebind(string json, JsonSerializerOptions options)
    {
        try
        {
            return JsonSerializer.Serialize(JsonSerializer.Deserialize<Holder>(json, options), options);
        }
        catch (Exception exception) when (exception is JsonException or ArgumentException)
        {
            return null;
        }
    }

    // Sets the key to 0, 1 and so on, up to the last repeat.
    private static string Repeated(string start, string key, string end)
    {
        StringBuilder builder = new(start);

        for (int i = 0; i < ManyRepeats; i++)
        {
            builder.Append(i == 0 ? "" : ",").Append(key).Append(i);
        }

        return builder.Append(end).ToString();
    }
}

file sealed class Holder
{
    public Dictionary<string, int>? Counts { get; set; }

    [JsonObjectCreationHandling(JsonObjectCreationHandling.Populate)]
    public Dictionary<string, int> Filled { get; set; } = [];

    public Dictionary<string, Dictionary<string, int>>? Grid { get; set; }

    [JsonObjectCreationHandling(JsonObjectCreationHandling.Populate)]
    public Pair? Kept { get; set; } = new();

    public List<Part>? List { get; set; }

    public int? Maybe { get; set; }

    public JsonNode? Node { get; set; }

    [JsonObjectCreationHandling(JsonObjectCreationHandling.Populate)]
    public List<int>? Numbers { get; set; } = [1];

    public Part? Part { get; set; }

    public Dictionary<string, Part>? Parts { get; set; }

    public Preferring? Prefers { get; set; }

    public object? Raw { get; set; }

    public string Text { get; set; } = "";
}

[JsonObjectCreationHandling(JsonObjectCreationHandling.Populate)]
file sealed class Preferring
{
    public Pair Kept { get; set; } = new();

    public List<int> Numbers { get; set; } = [1];

    public StructPair Point { get; set; }

    public int[] Values { get; set; } = [1];
}

file struct StructPair
{
    public int A { get; set; }

    public int B { get; set; }
}

file sealed class GetterHolder
{
    public Pair Got { get; } = new();

    public Dictionary<string, int> Map { get; } = [];
}

file sealed class Pair
{
    public int A { get; set; }

    public int B { get; set; }
}

file sealed class Part
{
    public required int Kind { get; set; }

    public string? Path { get; set; }
}
