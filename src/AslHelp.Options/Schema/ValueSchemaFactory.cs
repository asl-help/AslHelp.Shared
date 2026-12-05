using AslHelp.Options.Contracts;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.Json.Nodes;

namespace AslHelp.Options.Schema;

/// <summary>
///     Creates the schemas of values that don't refer to <c>$defs</c>: numbers, enums, leaves, untyped values and the
///     parts that state the rules of the validation attributes.
/// </summary>
internal static class ValueSchemaFactory
{
    // A number of an enum, with the white space around it that the reader trims.
    private const string NumberText = WhiteSpace + "[+-]?[0-9]+" + WhiteSpace;

    // A rest of a colon key into a dictionary with string keys: one key of any text but the empty one, as the reader
    // takes it.
    private const string StringKeyBody = @"[\s\S]+";

    // White space around an enum name or number, which the reader trims with char.IsWhiteSpace. The class lists the
    // characters of char.IsWhiteSpace instead of \s, because \s takes U+FEFF in JavaScript, misses U+0085 there and
    // only takes ASCII under RegexOptions.ECMAScript, which .NET validators use.
    private const string WhiteSpace = @"[\t\n\v\f\r \u0085\u00A0\u1680\u2000-\u200A\u2028\u2029\u202F\u205F\u3000]*";

    public static JsonNode AnySchema(AnyKind kind)
    {
        return kind switch
        {
            AnyKind.Object => new JsonObject { ["type"] = "object" },
            AnyKind.Array => new JsonObject { ["type"] = "array" },
            AnyKind.Value => new JsonObject { ["type"] = new JsonArray("string", "number", "boolean") },
            _ => true,
        };
    }

    // Returns the schema of an enum value. Its enum lists the names and aliases for an editor to complete. Its pattern
    // takes them and the C# names in any ASCII letter case, joined by commas with white space around them, as the reader
    // takes them. When the settings take numbers, it also takes a string of a whole number with white space around it
    // and a JSON number of the underlying type.
    public static JsonObject ChoiceSchema(ChoiceNames names)
    {
        JsonArray parts =
        [
            new JsonObject { ["enum"] = new JsonArray([.. names.Names.Select(static name => (JsonNode)name)]) },
            new JsonObject { ["type"] = "string", ["pattern"] = "^" + NamesText(names) + "$" },
        ];

        if (names.AllowsNumbers)
        {
            parts.Add(new JsonObject { ["type"] = "string", ["pattern"] = "^" + NumberText + "$" });
            parts.Add(new JsonObject { ["type"] = "integer", ["minimum"] = names.Minimum, ["maximum"] = names.Maximum });
        }

        return new() { ["anyOf"] = parts };
    }

    // Returns the schemas of the spellings the reader reads as 1 value of an enum. The first takes names joined by commas
    // whose bits together are the value, with a lookahead for each bit of the value, because a pattern can't combine the
    // bits of the names. The others take the number of the value when the settings take numbers.
    public static IEnumerable<JsonNode> ChoiceValueSchemas(
        ChoiceNames names,
        ulong bits)
    {
        List<(string Name, ulong Bits)> parts = [];

        foreach (string name in names.MatchedNames)
        {
            if (names.TryGetBits(name, out ulong nameBits) && (nameBits & ~bits) == 0)
            {
                parts.Add((name, nameBits));
            }
        }

        if (parts.Count > 0 && parts.Aggregate(0UL, static (covered, part) => covered | part.Bits) == bits)
        {
            string namePattern = "(?:" + AnyCaseAlternation(parts.Select(static part => part.Name)) + ")" + WhiteSpace;
            StringBuilder hasBits = new();

            for (ulong rest = bits; rest != 0; rest &= rest - 1)
            {
                ulong bit = rest & unchecked(0 - rest);
                string withBit = AnyCaseAlternation(parts.Where(part => (part.Bits & bit) != 0).Select(static part => part.Name));
                hasBits.Append("(?=(?:[^,]*,)*").Append(WhiteSpace).Append("(?:").Append(withBit).Append(')').Append(WhiteSpace).Append("(?:,|$))");
            }

            yield return new JsonObject
            {
                ["type"] = "string",
                ["pattern"] = "^" + hasBits + WhiteSpace + namePattern + "(?:," + WhiteSpace + namePattern + ")*(?:," + WhiteSpace + ")?$",
            };
        }

        if (names.AllowsNumbers)
        {
            bool isNegative = names.IsSigned && unchecked((long)bits) < 0;
            string digits = (isNegative ? unchecked(0 - bits) : bits).ToString(CultureInfo.InvariantCulture);
            string sign = isNegative ? "-" : bits == 0 ? "[+-]?" : @"\+?";

            yield return new JsonObject { ["type"] = "string", ["pattern"] = "^" + WhiteSpace + sign + "0*" + digits + WhiteSpace + "$" };
            yield return new JsonObject { ["enum"] = new JsonArray(isNegative ? JsonValue.Create(unchecked((long)bits)) : JsonValue.Create(bits)) };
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

    public static JsonObject DecimalSchema()
    {
        return new()
        {
            ["type"] = "number",
            ["minimum"] = NumberNode("-79228162514264337593543950335"),
            ["maximum"] = NumberNode("79228162514264337593543950335"),
        };
    }

    // A float takes every number that reads as a double below the midpoint between float.MaxValue and 2^128, as the
    // reader does, and that midpoint is a double.
    public static JsonObject FloatSchema(FloatContract number)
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

    public static JsonObject IntegerSchema(IntegerContract integer)
    {
        // A pointer-sized integer is described with the 64-bit range, whatever process exports the schema.
        JsonNode minimum = integer.Type == typeof(nint) ? long.MinValue : integer.Type == typeof(nuint) ? 0 : integer.Minimum;
        JsonNode maximum = integer.Type == typeof(nint) ? long.MaxValue : integer.Type == typeof(nuint) ? ulong.MaxValue : integer.Maximum;

        return new()
        {
            ["anyOf"] = new JsonArray(
                new JsonObject { ["type"] = "integer", ["minimum"] = minimum, ["maximum"] = maximum },
                new JsonObject { ["type"] = "string", ["pattern"] = integer.IsSigned ? "^-?0[xX][0-9a-fA-F]+$" : "^0[xX][0-9a-fA-F]+$" }),
        };
    }

    // The rest of a colon key into a dictionary, which the reader reads as one key of the dictionary.
    public static string KeyBody(TypeContract key)
    {
        return key switch
        {
            IntegerContract { IsSigned: true } => "(?:[+-]?[0-9]+|-?0[xX][0-9a-fA-F]+)",
            IntegerContract => "(?:[0-9]+|0[xX][0-9a-fA-F]+)",
            ChoiceContract { Names: var names } => "(?:" + NamesText(names) + (names.AllowsNumbers ? "|" + NumberText : "") + ")",
            SerializerKeyContract { Form.Pattern: { } pattern } => "(?:" + pattern + ")",
            _ => StringKeyBody,
        };
    }

    // A converter of the author reads whatever it reads, so the schema takes any value. Every other leaf is a string
    // of the form the reader checks, written here instead of taken from JsonSchemaExporter, whose output differs
    // between the versions of System.Text.Json.
    public static JsonNode LeafSchema(LeafContract leaf)
    {
        if (leaf.Form is not { } form)
        {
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
                    // An infinite bound leaves its side open, and JSON has no number for it.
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

    private static string AnyCaseAlternation(IEnumerable<string> names)
    {
        StringBuilder builder = new();

        foreach (string name in names)
        {
            if (builder.Length > 0)
            {
                builder.Append('|');
            }

            foreach (char c in name)
            {
                if (c is (>= 'a' and <= 'z') or (>= 'A' and <= 'Z'))
                {
                    builder.Append('[').Append(char.ToLowerInvariant(c)).Append(char.ToUpperInvariant(c)).Append(']');
                }
                else
                {
                    SchemaKeys.AppendEscaped(builder, c);
                }
            }
        }

        return builder.ToString();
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

    // Returns the pattern of a list of enum members in 1 string, separated by commas, with white space around each member
    // and an optional comma at the end.
    private static string NamesText(ChoiceNames names)
    {
        string namePattern = "(?:" + AnyCaseAlternation(names.MatchedNames) + ")" + WhiteSpace;

        return WhiteSpace + namePattern + "(?:," + WhiteSpace + namePattern + ")*(?:," + WhiteSpace + ")?";
    }

    // Writes the number as the text it has, so a bound is exactly what the author declared and what the reader
    // compares against, on every framework.
    private static JsonNode NumberNode(string text)
    {
        return JsonNode.Parse(text)!;
    }
}
