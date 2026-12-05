using AslHelp.Options.Errors;
using Json.Schema;
using NUnit.Framework;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace AslHelp.Options.Tests;

[TestFixture]
public class SchemaRoundTripTests
{
    private static readonly MethodInfo _export = typeof(OptionsSchemaExporter).GetMethods()
        .Single(static method => method.Name == nameof(OptionsSchemaExporter.Export)
            && method.IsGenericMethodDefinition
            && method.GetParameters().Length == 2);

    private static readonly ConcurrentDictionary<(Type, OptionsProfile), JsonSchema> _schemas = new();

    private const string RepeatPlaceholder = "repeat-placeholder";

    private static readonly string[] _addedKeys = ["zz", "zz:a", "a::b", ":", "$schema"];

    private static readonly string[] _values =
    [
        "null", "0", "1.5", "-1", "\"x\"", "\"\"", "\"0x10\"", "true", "[]", "{}", "[null]", """{"zz":1}""", "\"debug\"",
        "99999999999999999999",
    ];

    /// <summary>
    ///     Gets every case under every profile, with the cases of the default profile renamed for the others.
    /// </summary>
    public static IEnumerable<TestCaseData> ProfiledCases
        => OptionsProfiles.All.SelectMany(static profile => OptionsCases.For(profile)
            .Select(@case => new TestCaseData(profile, @case).SetArgDisplayNames(profile.Name, @case.Name)));

    // A document gets the same verdict from the reader and the schema of the same settings, apart from the listed exceptions.
    [TestCaseSource(nameof(ProfiledCases))]
    public void Case_ReaderAndSchemaAgree(OptionsProfile profile, OptionsCase @case)
    {
        // A pattern that times out in the reader would run without a limit in the validator.
        if (@case.Expect is ExpectFail fail && fail.Errors.Any(static error => error.Kind == OptionsErrorKind.PatternTimeout))
        {
            Assert.Ignore("The validator matches without a time limit.");
        }

        bool schemaAccepts = Validate(@case.Type, profile, @case.Json);

        if (!@case.Profiles.DefaultIfEmpty(OptionsProfiles.Default).Contains(profile))
        {
            var (_, errors) = TypedReader.Read(@case.Type, @case.Json, profile.Settings);
            bool listed = errors is not null && (errors.Errors.All(IsOnTheList) || @case.Expect is ExpectFail { SchemaAccepts: > 0 });

            Assert.That(schemaAccepts == (errors is null) || (listed && schemaAccepts), Is.True, errors?.Message ?? "The reader takes the document.");
            return;
        }

        switch (@case.Expect)
        {
            case ExpectOk:
            {
                Assert.That(schemaAccepts, Is.True, "The reader takes the document, so the schema has to.");
                break;
            }
            case ExpectFail { SchemaAccepts: > 0 } accepted:
            {
                Assert.That(schemaAccepts, Is.True, $"The case is on the list as exception {accepted.SchemaAccepts}, so the schema takes it.");
                break;
            }
            default:
            {
                Assert.That(schemaAccepts, Is.False, "The reader refuses the document, so the schema has to.");
                break;
            }
        }
    }

    // Every exception a case names is on the list of 2.9, and each one that the corpus can show has a case.
    [Test]
    public void Exceptions_AreAllOnTheList()
    {
        int[] named =
        [
            .. OptionsCases.Declared
                .Select(static @case => @case.Expect)
                .OfType<ExpectFail>()
                .Select(static fail => fail.SchemaAccepts)
                .Where(static reason => reason > 0)
                .Distinct()
                .OrderBy(static reason => reason),
        ];

        // 5 needs a 32-bit process. 9 needs a reader on another framework than the exporter, because the frameworks
        // fold some letters outside ASCII differently. A test run doesn't have either.
        Assert.That(named, Is.EqualTo([1, 2, 3, 4, 6, 7, 8, 10, 11, 12, 13, 14]));
    }

    // JSON Schema core 4.2.1 leaves an object with a key twice undefined. JsonSchema.Net 8.0.5 reads the first occurrence
    // while the reader takes the last. So a decider set twice is a document the reader takes and the validator refuses.
    [Test]
    public void Validate_RepeatedDecider_ReadsTheFirstOccurrence()
    {
        const string Json = """{"size":1,"output":{"kind":"file","kind":"console"}}""";

        using (Assert.EnterMultipleScope())
        {
            Assert.That(TypedReader.Read(typeof(Widget), Json).Errors?.Message, Is.Null);
            Assert.That(Validate(typeof(Widget), OptionsProfiles.Default, Json), Is.False);
        }
    }

    // Every document a profile reads, changed at every place, gets the same verdict from the reader and the schema of
    // that profile. Where they disagree, the reader error has to be one the schema can't state, as IsOnTheList checks.
    [TestCaseSource(typeof(OptionsProfiles), nameof(OptionsProfiles.All))]
    public void Mutations_ReaderAndSchemaAgree(OptionsProfile profile)
    {
        List<string> disagreements = [];
        int documents = 0;

        foreach (var @case in OptionsCases.For(profile))
        {
            if (TypedReader.Read(@case.Type, @case.Json, profile.Settings).Errors is not null || ParseNode(profile, @case.Json) is not { } root)
            {
                continue;
            }

            foreach (string mutated in Mutations(root))
            {
                documents++;

                var (_, errors) = TypedReader.Read(@case.Type, mutated, profile.Settings);
                bool schemaAccepts = Validate(@case.Type, profile, mutated);

                if ((errors is null) == schemaAccepts || (errors is not null && schemaAccepts && errors.Errors.All(IsOnTheList)))
                {
                    continue;
                }

                string reader = errors?.Message.Replace('\n', ' ') ?? "ok";
                disagreements.Add($"{@case.Name}: {mutated} -> reader {reader}, schema {(schemaAccepts ? "accepts" : "refuses")}");
            }
        }

        Assert.That(
            disagreements,
            Is.Empty,
            $"{disagreements.Count} of {documents} documents disagree:\n{string.Join("\n", disagreements.Take(40))}");
    }

    // The errors the schema can't state, by the list of 2.9: duplicate keys where the profile refuses repeated keys,
    // depth, a hex string past its range, a dictionary key of a type without a pattern, a value that only fails in a
    // leaf type, a converter or another validation attribute, and an enum string or key that isn't a name of the enum.
    private static bool IsOnTheList(OptionsError error)
    {
        bool isHexOutOfRange = error.Kind == OptionsErrorKind.OutOfRange
            && (error.Message.Contains(", not 0x", StringComparison.OrdinalIgnoreCase)
                || error.Message.Contains(", not -0x", StringComparison.OrdinalIgnoreCase));

        return isHexOutOfRange
            || error.Kind is OptionsErrorKind.DuplicateKey
                or OptionsErrorKind.TooDeep
                or OptionsErrorKind.InvalidValue
                or OptionsErrorKind.PatternTimeout
                or OptionsErrorKind.UnknownChoice;
    }

    // Changes the document at every place. It swaps each value for another kind, removes each key or writes it in another
    // letter case, adds keys to each object, writes each key a 2nd time and turns each section into colon keys or sets it
    // both ways.
    private static IEnumerable<string> Mutations(JsonNode root)
    {
        foreach (var steps in Places(root, []))
        {
            foreach (string value in _values)
            {
                yield return Change(root, steps, (parent, last) => Set(parent, last, JsonNode.Parse(value)));
            }

            if (steps.LastOrDefault() is string lastKey)
            {
                yield return Change(root, steps, static (parent, last) => ((JsonObject)parent!).Remove((string)last!));

                if (OtherCase(lastKey) is { } otherCase)
                {
                    yield return Change(root, steps, (parent, last) => Rename((JsonObject)parent!, (string)last!, otherCase));
                }
            }

            if (Find(root, steps) is not JsonObject section)
            {
                continue;
            }

            foreach (string key in _addedKeys)
            {
                yield return Change(root, [.. steps, key], static (parent, last) => ((JsonObject)parent!)[(string)last!] = 1);
            }

            foreach (var pair in section)
            {
                string key = pair.Key;

                yield return Repeat(root, [.. steps, key]);

                if (pair.Value is JsonObject { Count: > 0 } inner)
                {
                    yield return Change(root, [.. steps, key], (parent, last) => Spread((JsonObject)parent!, key, inner, keepSection: false));
                    yield return Change(root, [.. steps, key], (parent, last) => Spread((JsonObject)parent!, key, inner, keepSection: true));
                }
            }
        }
    }

    private static IEnumerable<List<object>> Places(
        JsonNode? node,
        List<object> steps)
    {
        yield return steps;

        switch (node)
        {
            case JsonObject section:
            {
                foreach (var pair in section)
                {
                    foreach (var place in Places(pair.Value, [.. steps, pair.Key]))
                    {
                        yield return place;
                    }
                }

                break;
            }
            case JsonArray list:
            {
                for (int i = 0; i < list.Count; i++)
                {
                    foreach (var place in Places(list[i], [.. steps, i]))
                    {
                        yield return place;
                    }
                }

                break;
            }
        }
    }

    // Applies a change to a copy of the document, at the parent of the last step.
    private static string Change(
        JsonNode root,
        List<object> steps,
        Action<JsonNode?, object?> change)
    {
        JsonObject holder = new() { ["root"] = root.DeepClone() };
        List<object> path = ["root", .. steps];

        change(Find(holder, path.GetRange(0, path.Count - 1)), path.Last());
        return holder["root"]?.ToJsonString() ?? "null";
    }

    private static JsonNode? Find(
        JsonNode? node,
        List<object> steps)
    {
        foreach (object step in steps)
        {
            node = step is string key ? node![key] : node![(int)step];
        }

        return node;
    }

    private static void Set(
        JsonNode? parent,
        object? last,
        JsonNode? value)
    {
        if (last is string key)
        {
            parent![key] = value;
        }
        else
        {
            parent![(int)last!] = value;
        }
    }

    // Returns the key with each ASCII letter in the other case. A key without one gets null.
    private static string? OtherCase(string key)
    {
        char[] swapped = [.. key.Select(static c => c is >= 'a' and <= 'z' ? (char)(c - 32) : c is >= 'A' and <= 'Z' ? (char)(c + 32) : c)];
        string other = new(swapped);

        return other == key ? null : other;
    }

    // Writes the value of a key under another key, in the place of the key.
    private static void Rename(
        JsonObject parent,
        string key,
        string renamed)
    {
        var pairs = parent.ToList();
        parent.Clear();

        foreach (var pair in pairs)
        {
            parent[pair.Key == key ? renamed : pair.Key] = pair.Value;
        }
    }

    // Writes the last key of the steps a 2nd time with a copy of its value, at the end of its object. It copies the value
    // because a validator reads the 1st occurrence and the reader takes the last, so another value is exception 11 either
    // way. A JsonObject can't have a key twice, so the copy goes under a placeholder key whose text is then replaced.
    private static string Repeat(
        JsonNode root,
        List<object> steps)
    {
        string key = (string)steps.Last();
        string text = Change(root, steps, static (parent, last) => parent![RepeatPlaceholder] = parent[(string)last!]?.DeepClone());

        return text.Replace(JsonValue.Create(RepeatPlaceholder).ToJsonString(), JsonValue.Create(key).ToJsonString(), StringComparison.Ordinal);
    }

    // Turns "a": {"b": v} into "a:b": v, or keeps the section and adds "a:b" as well.
    private static void Spread(
        JsonObject parent,
        string key,
        JsonObject section,
        bool keepSection)
    {
        if (!keepSection)
        {
            _ = parent.Remove(key);
        }

        foreach (var pair in section)
        {
            parent[key + ":" + pair.Key] = pair.Value?.DeepClone();

            if (keepSection)
            {
                break;
            }
        }
    }

    // Validates the document against the schema of the profile. Text the profile can't parse, such as a comment that
    // it refuses, counts as refused.
    private static bool Validate(Type type, OptionsProfile profile, string json)
    {
        var schema = _schemas.GetOrAdd(
            (type, profile),
            static key => JsonSchema.FromText(
                ((JsonObject)_export.MakeGenericMethod(key.Item1).Invoke(null, ["Case", key.Item2.Settings])!).ToJsonString()));
        using var document = Parse(profile, json);

        return document is not null && schema.Evaluate(document.RootElement, new EvaluationOptions()).IsValid;
    }

    // Parses a document that the mutations change. A document with a repeated key returns null, because a JsonObject
    // throws when it enumerates a key twice.
    private static JsonNode? ParseNode(OptionsProfile profile, string json)
    {
        try
        {
            return JsonNode.Parse(json, documentOptions: DocumentOptionsOf(profile) with { AllowDuplicateProperties = false });
        }
        catch (JsonException)
        {
            return null;
        }
    }

    // Parses the text with the options of DocumentOptionsOf. Text that doesn't parse returns null.
    private static JsonDocument? Parse(OptionsProfile profile, string json)
    {
        try
        {
            return JsonDocument.Parse(json, DocumentOptionsOf(profile));
        }
        catch (JsonException)
        {
            return null;
        }
    }

    // Returns the options with the comments and trailing commas of the profile, without a depth limit.
    private static JsonDocumentOptions DocumentOptionsOf(OptionsProfile profile)
    {
        return new()
        {
            AllowDuplicateProperties = true,
            AllowTrailingCommas = profile.Settings.Json.AllowTrailingCommas,
            CommentHandling = profile.Settings.Json.ReadCommentHandling,
            MaxDepth = int.MaxValue,
        };
    }
}
