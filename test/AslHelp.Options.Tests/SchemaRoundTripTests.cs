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
            && method.GetParameters().Length == 1);

    private static readonly JsonDocumentOptions _documentOptions = new()
    {
        AllowDuplicateProperties = true,
        AllowTrailingCommas = true,
        CommentHandling = JsonCommentHandling.Skip,
        MaxDepth = int.MaxValue,
    };

    private static readonly ConcurrentDictionary<Type, JsonSchema> _schemas = new();

    private static readonly string[] _addedKeys = ["zz", "zz:a", "a::b", ":", "$schema"];

    private static readonly string[] _values =
    [
        "null", "0", "1.5", "-1", "\"x\"", "\"\"", "\"0x10\"", "true", "[]", "{}", "[null]", """{"zz":1}""", "\"debug\"",
        "99999999999999999999",
    ];

    // A document the reader takes validates against the schema, and a document it refuses doesn't, except for the
    // closed list of documents that look the same to the schema.
    [TestCaseSource(typeof(OptionsCases), nameof(OptionsCases.All))]
    public void Case_ReaderAndSchemaAgree(OptionsCase @case)
    {
        // A pattern that times out in the reader would run without a limit in the validator.
        if (@case.Expect is ExpectFail fail && fail.Errors.Any(static error => error.Kind == OptionsErrorKind.PatternTimeout))
        {
            Assert.Ignore("The validator matches without a time limit.");
        }

        bool schemaAccepts = Validate(@case.Type, @case.Json);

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
            .. OptionsCases.All
                .Select(static @case => @case.Expect)
                .OfType<ExpectFail>()
                .Select(static fail => fail.SchemaAccepts)
                .Where(static reason => reason > 0)
                .Distinct()
                .OrderBy(static reason => reason),
        ];

        // 5 needs a 32-bit process, which a test run doesn't have.
        Assert.That(named, Is.EqualTo([1, 2, 3, 4, 6, 7, 8]));
    }

    // Every document the corpus reads, changed at every place, gets the same verdict from the reader and the schema,
    // or a reader error that's on the list of 2.9.
    [Test]
    public void Mutations_ReaderAndSchemaAgree()
    {
        List<string> disagreements = [];
        int documents = 0;

        foreach (var @case in OptionsCases.All.Where(static @case => @case.Expect is ExpectOk))
        {
            if (JsonNode.Parse(@case.Json, documentOptions: _documentOptions) is not { } root)
            {
                continue;
            }

            foreach (string mutated in Mutations(root))
            {
                documents++;

                var (_, errors) = TypedReader.Read(@case.Type, mutated);
                bool schemaAccepts = Validate(@case.Type, mutated);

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

    // The errors the schema can't state, by the list of 2.9: duplicate keys, depth, a hex string past its range, and
    // a value only a leaf type, a converter or another validation attribute refuses.
    private static bool IsOnTheList(OptionsError error)
    {
        bool isHexOutOfRange = error.Kind == OptionsErrorKind.OutOfRange
            && (error.Message.Contains(", not 0x", StringComparison.Ordinal) || error.Message.Contains(", not -0x", StringComparison.Ordinal));

        return isHexOutOfRange
            || error.Kind is OptionsErrorKind.DuplicateKey
                or OptionsErrorKind.TooDeep
                or OptionsErrorKind.InvalidValue
                or OptionsErrorKind.PatternTimeout;
    }

    // Changes the document at every place: each value swapped for another kind, each key removed, keys added to each
    // object, and each section turned into colon keys or set both ways.
    private static IEnumerable<string> Mutations(JsonNode root)
    {
        foreach (var steps in Places(root, []))
        {
            foreach (string value in _values)
            {
                yield return Change(root, steps, (parent, last) => Set(parent, last, JsonNode.Parse(value)));
            }

            if (steps.LastOrDefault() is string)
            {
                yield return Change(root, steps, static (parent, last) => ((JsonObject)parent!).Remove((string)last!));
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

    private static bool Validate(Type type, string json)
    {
        var schema = _schemas.GetOrAdd(
            type,
            static type => JsonSchema.FromText(((JsonObject)_export.MakeGenericMethod(type).Invoke(null, ["Case"])!).ToJsonString()));
        using var document = JsonDocument.Parse(json, _documentOptions);

        return schema.Evaluate(document.RootElement, new EvaluationOptions()).IsValid;
    }
}
