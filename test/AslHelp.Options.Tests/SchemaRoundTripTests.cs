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

    public static IEnumerable<TestCaseData> ProfiledCases
        => OptionsProfiles.All.SelectMany(static profile => OptionsCases.For(profile)
            .Select(@case => new TestCaseData(profile, @case).SetArgDisplayNames(profile.Name, @case.Name)));

    // The schema only takes a document that fails to read if JSON Schema can't express the rule.
    [TestCaseSource(nameof(ProfiledCases))]
    public void Case_ReaderAndSchemaAgree(OptionsProfile profile, OptionsCase @case)
    {
        // Skips a pattern that times out, because the validator doesn't have a time limit.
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

    // Every rule that the schema can't express needs a case, if a test run can show it.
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

        // Leaves out 5, which needs a 32-bit process, and 9, which needs a reader on another framework than the exporter.
        Assert.That(named, Is.EqualTo([1, 2, 3, 4, 6, 7, 8, 10, 11, 12, 13, 14]));
    }

    // JSON Schema doesn't define a repeated key. JsonSchema.Net 8.0.5 reads the first value and the reader takes the last.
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

    // Changes every document that reads at every place, because the cases alone don't cover every combination.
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

    // Returns `true` for an error that the schema can't express, such as a value that only fails in a converter.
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

    // Changes values, removes, renames, adds and repeats keys, and turns sections into colon keys.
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

    // Applies the change to a copy, so every change starts from the same document.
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

    // Returns `null` for a key without ASCII letters.
    private static string? OtherCase(string key)
    {
        char[] swapped = [.. key.Select(static c => c is >= 'a' and <= 'z' ? (char)(c - 32) : c is >= 'A' and <= 'Z' ? (char)(c + 32) : c)];
        string other = new(swapped);

        return other == key ? null : other;
    }

    // Keeps the place of the key in the object.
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

    // Repeats the key with the same value, because the validator reads the first value and the reader takes the last.
    private static string Repeat(
        JsonNode root,
        List<object> steps)
    {
        string key = (string)steps.Last();
        // Writes the copy under a placeholder key and renames it in the text, because a `JsonObject` can't have a key twice.
        string text = Change(root, steps, static (parent, last) => parent![RepeatPlaceholder] = parent[(string)last!]?.DeepClone());

        return text.Replace(JsonValue.Create(RepeatPlaceholder).ToJsonString(), JsonValue.Create(key).ToJsonString(), StringComparison.Ordinal);
    }

    // Turns `"a": {"b": 1}` into `"a:b": 1`, or keeps the section and adds the first colon key.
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

    // Counts text that doesn't parse under the profile as not valid.
    private static bool Validate(Type type, OptionsProfile profile, string json)
    {
        var schema = _schemas.GetOrAdd(
            (type, profile),
            static key => JsonSchema.FromText(
                ((JsonObject)_export.MakeGenericMethod(key.Item1).Invoke(null, ["Case", key.Item2.Settings])!).ToJsonString()));
        using var document = Parse(profile, json);

        return document is not null && schema.Evaluate(document.RootElement, new EvaluationOptions()).IsValid;
    }

    // Returns `null` for a repeated key, because a `JsonObject` throws for it when something enumerates it.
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

    // Returns `null` for text that doesn't parse.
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

    // Leaves out the depth limit, because the schema can't express it.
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
