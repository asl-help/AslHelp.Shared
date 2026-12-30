using AslHelp.Options.Contracts;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;

namespace AslHelp.Options.Schema;

/// <summary>
///     Creates the schemas of values that don't refer to <c>$defs</c>, and of the rules of validation attributes.
/// </summary>
internal static class ValueSchemas
{
    // Takes any text but the empty string, because only the reader checks the names of an enum key.
    private const string StringKeyBody = @"[\s\S]+";

    public static JsonNode Any(AnyKind kind)
    {
        return kind switch
        {
            AnyKind.Object => new JsonObject { ["type"] = "object" },
            AnyKind.Array => new JsonObject { ["type"] = "array" },
            AnyKind.Value => new JsonObject { ["type"] = new JsonArray("string", "number", "boolean") },
            _ => true,
        };
    }

    // Lists the names for an editor to complete but takes any string, because only the reader checks the spelling.
    public static JsonObject Choice(ChoiceNames names)
    {
        JsonArray parts = [NameList(names), new JsonObject { ["type"] = "string" }];

        if (names.AllowsNumbers)
        {
            parts.Add(new JsonObject { ["type"] = "integer", ["minimum"] = names.Minimum, ["maximum"] = names.Maximum });
        }

        return new() { ["anyOf"] = parts };
    }

    // Lists the names for an editor to complete but takes any key, because only the reader checks the spelling.
    public static JsonObject ChoiceKey(ChoiceNames names)
    {
        return new() { ["anyOf"] = new JsonArray(NameList(names), new JsonObject { ["type"] = "string" }) };
    }

    // Leaves out other spellings, such as names joined by commas, so the schema doesn't apply `[RequiredWhen]` to them.
    public static IEnumerable<JsonNode> ChoiceValues(
        ChoiceNames names,
        ulong bits)
    {
        foreach (var entry in names.Entries)
        {
            if (entry.Bits == bits)
            {
                yield return entry.Name;
            }
        }

        if (names.AllowsNumbers)
        {
            yield return names.IsSigned ? JsonValue.Create(unchecked((long)bits)) : JsonValue.Create(bits);
        }
    }

    public static JsonObject Combine(List<JsonNode> parts)
    {
        if (parts.Count == 1)
        {
            return parts[0] as JsonObject ?? [];
        }

        return new() { ["allOf"] = new JsonArray([.. parts]) };
    }

    public static JsonObject CountPart(
        CountRule rule,
        TypeContract type)
    {
        return type switch
        {
            StringContract => LengthPart("minLength", rule.Minimum, "maxLength", rule.Maximum),
            ListContract => LengthPart("minItems", rule.Minimum, "maxItems", rule.Maximum),
            _ => LengthPart("minProperties", rule.Minimum, "maxProperties", rule.Maximum),
        };
    }

    public static JsonObject Decimal()
    {
        return new()
        {
            ["type"] = "number",
            ["minimum"] = NumberNode("-79228162514264337593543950335"),
            ["maximum"] = NumberNode("79228162514264337593543950335"),
        };
    }

    // Excludes the midpoint between `float.MaxValue` and 2^128, because the reader does too.
    public static JsonObject Float(FloatContract number)
    {
        return number.IsSingle
            ? new()
            {
                ["type"] = "number",
                ["exclusiveMinimum"] = NumberNode("-3.4028235677973366E+38"),
                ["exclusiveMaximum"] = NumberNode("3.4028235677973366E+38"),
            }
            : new()
            {
                ["type"] = "number",
                ["minimum"] = NumberNode("-1.7976931348623157E+308"),
                ["maximum"] = NumberNode("1.7976931348623157E+308"),
            };
    }

    public static JsonObject Integer(IntegerContract integer)
    {
        // Uses the 64-bit range for a pointer-sized integer, so every process exports the same schema.
        JsonNode minimum = integer.Type == typeof(nint) ? long.MinValue : integer.Type == typeof(nuint) ? 0 : integer.Minimum;
        JsonNode maximum = integer.Type == typeof(nint) ? long.MaxValue : integer.Type == typeof(nuint) ? ulong.MaxValue : integer.Maximum;

        return new()
        {
            ["anyOf"] = new JsonArray(
                new JsonObject { ["type"] = "integer", ["minimum"] = minimum, ["maximum"] = maximum },
                new JsonObject { ["type"] = "string", ["pattern"] = integer.IsSigned ? "^-?0[xX][0-9a-fA-F]+$" : "^0[xX][0-9a-fA-F]+$" }),
        };
    }

    // Matches 1 key of the dictionary, without anchors.
    public static string KeyBody(TypeContract key)
    {
        return key switch
        {
            IntegerContract { IsSigned: true } => "(?:[+-]?[0-9]+|-?0[xX][0-9a-fA-F]+)",
            IntegerContract => "(?:[0-9]+|0[xX][0-9a-fA-F]+)",
            SerializerKeyContract { Form.Pattern: { } pattern } => "(?:" + pattern + ")",
            _ => StringKeyBody,
        };
    }

    // Doesn't use `JsonSchemaExporter`, because its output differs between the versions of System.Text.Json.
    public static JsonNode Leaf(LeafContract leaf)
    {
        if (leaf.Form is not { } form)
        {
            // Takes any value, because the schema can't state what the converter reads.
            return true;
        }

        JsonObject schema = new() { ["type"] = "string" };

        if (form.Format is { } format)
        {
            schema["format"] = format;
        }

        if (form.Pattern is { } pattern)
        {
            schema["pattern"] = "^(?:" + pattern + ")$";
        }

        if (form.ContentEncoding is { } encoding)
        {
            schema["contentEncoding"] = encoding;
        }

        return schema;
    }

    public static List<JsonNode> RuleParts(IReadOnlyList<ValueRule> rules)
    {
        List<JsonNode> parts = [];

        foreach (var rule in rules)
        {
            switch (rule)
            {
                case RangeRule range:
                {
                    // Leaves out an infinite bound, because JSON doesn't have a number for it.
                    JsonObject part = [];

                    if (!range.Minimum.IsInfinite)
                    {
                        part[range.MinimumIsExclusive ? "exclusiveMinimum" : "minimum"] = NumberNode(range.Minimum.Text);
                    }

                    if (!range.Maximum.IsInfinite)
                    {
                        part[range.MaximumIsExclusive ? "exclusiveMaximum" : "maximum"] = NumberNode(range.Maximum.Text);
                    }

                    parts.Add(part);
                    break;
                }
                case LengthRule length:
                {
                    parts.Add(LengthPart("minLength", length.Minimum, "maxLength", length.Maximum));
                    break;
                }
                case PatternRule pattern:
                {
                    parts.Add(new JsonObject { ["pattern"] = "^(?:" + pattern.Pattern + ")$" });
                    break;
                }
            }
        }

        return parts;
    }

    public static JsonNode WithNull(
        JsonNode schema,
        bool isNullable)
    {
        if (!isNullable || schema is JsonValue)
        {
            return schema;
        }

        if (schema is JsonObject { Count: 1 } single && single["anyOf"] is JsonArray branches)
        {
            branches.Add(new JsonObject { ["type"] = "null" });
            return single;
        }

        return new JsonObject { ["anyOf"] = new JsonArray(schema, new JsonObject { ["type"] = "null" }) };
    }

    private static JsonObject LengthPart(
        string minimumKey,
        int minimum,
        string maximumKey,
        int maximum)
    {
        JsonObject part = [];

        if (minimum > 0)
        {
            part[minimumKey] = minimum;
        }

        if (maximum < int.MaxValue)
        {
            part[maximumKey] = maximum;
        }

        return part;
    }

    private static JsonObject NameList(ChoiceNames names)
    {
        return new() { ["enum"] = new JsonArray([.. names.Names.Select(static name => (JsonNode)name)]) };
    }

    // Parses the text, because a conversion to `double` could change the bound.
    private static JsonNode NumberNode(string text)
    {
        return JsonNode.Parse(text)!;
    }
}
