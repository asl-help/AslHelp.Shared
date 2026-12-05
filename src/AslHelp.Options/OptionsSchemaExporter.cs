using AslHelp.Options.Contracts;
using AslHelp.Options.Reading;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.Json.Nodes;

namespace AslHelp.Options;

/// <summary>
///     Provides a method that exports the JSON schema of the documents <see cref="OptionsReader"/> reads.
/// </summary>
/// <remarks>
///     <para>
///         The schema is generated from the same contract the reader checks a document against, so every document the
///         reader takes validates against the schema. It states the colon keys of every object, an enum name in any
///         ASCII letter case, both spellings of an integer, the rules of the validation attributes,
///         <see cref="RequiredWhenAttribute"/> and <see cref="RequiredAnyOfAttribute"/>.
///     </para>
///     <para>
///         The schema follows the settings of the read. It takes keys in any letter case when
///         <see cref="System.Text.Json.JsonSerializerOptions.PropertyNameCaseInsensitive"/> is on. It takes unknown keys
///         where the reader drops them. The depth, comments and trailing commas of the settings aren't part of a schema.
///     </para>
///     <para>
///         The schema takes a few documents the reader refuses, because JSON Schema can't state their rules: a key that
///         is set twice when the settings refuse repeated keys, a document that nests deeper than
///         <see cref="System.Text.Json.JsonSerializerOptions.MaxDepth"/> levels, a hex string past the range of its type
///         or its <see cref="System.ComponentModel.DataAnnotations.RangeAttribute"/>, an integer dictionary key or the
///         number of an enum key past the range of its type, a pointer-sized integer past the range of a 32-bit process,
///         a date, a URI or another value System.Text.Json reads itself that has the right form and still isn't valid,
///         such as the time span <c>25:00:00</c>, a value that fails in a converter, in another validation attribute or in
///         <see cref="System.ComponentModel.DataAnnotations.IValidatableObject.Validate"/>, a regular
///         expression that JavaScript reads differently from .NET, a number that a validator compares with less precision
///         than the reader does, a dictionary key that System.Text.Json fails to read when its type doesn't have a
///         pattern, such as the key <c>x</c> of a <see cref="double"/> dictionary, a key that ends in a line feed,
///         which a validator on .NET regular expressions can match with the pattern of a key, and a number with an
///         exponent that System.Text.Json on .NET Framework fails to read, such as <c>1e-2147483648</c> for a
///         <see cref="double"/>.
///     </para>
///     <para>
///         A <see cref="float"/>, <see cref="double"/> or <see cref="decimal"/> dictionary key such as <c>1e400</c> can
///         read on one framework and fail on another, because the runtime reads its text.
///     </para>
///     <para>
///         JSON Schema doesn't define an object that sets a key twice. The reader takes the last value of such a key. A
///         validator that reads another value of it can disagree with the reader about the document.
///     </para>
///     <para>
///         For a key with a letter outside ASCII, a reader on .NET can disagree with a schema exported on .NET Framework
///         and the other way around, because the 2 frameworks fold some of those letters differently.
///     </para>
/// </remarks>
public static class OptionsSchemaExporter
{
    /// <summary>
    ///     Exports the schema of the documents <see cref="OptionsReader.Read{T}(string, string)"/> reads into an
    ///     options type.
    /// </summary>
    /// <typeparam name="T">The options type.</typeparam>
    /// <param name="title">The title of the schema.</param>
    /// <returns>
    ///     A new draft 2020-12 schema, which opens with the draft and the title. Each nested options type is 1 entry in
    ///     <c>$defs</c>.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="title"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     <typeparamref name="T"/> or a type it reaches has an invalid declaration.
    /// </exception>
    public static JsonObject Export<T>(string title)
    {
        return Export<T>(title, OptionsReaderSettings.Default);
    }

    /// <summary>
    ///     Exports the schema of the documents <see cref="OptionsReader.Read{T}(string, string, OptionsReaderSettings)"/>
    ///     reads into an options type with the same settings.
    /// </summary>
    /// <typeparam name="T">The options type.</typeparam>
    /// <param name="title">The title of the schema.</param>
    /// <param name="settings">The settings of the read the schema describes.</param>
    /// <returns>
    ///     A new draft 2020-12 schema, which opens with the draft and the title. Each nested options type is 1 entry in
    ///     <c>$defs</c>.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="title"/> or <paramref name="settings"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     <typeparamref name="T"/> or a type it reaches has an invalid declaration.
    /// </exception>
    public static JsonObject Export<T>(
        string title,
        OptionsReaderSettings settings)
    {
        ArgumentNullException.ThrowIfNull(title);
        ArgumentNullException.ThrowIfNull(settings);

        return new SchemaBuilder(settings).Build(title, RootContract.Get(typeof(T), settings));
    }

    /// <summary>
    ///     Exports the schema of the documents <see cref="OptionsReader.Read(IReadOnlyList{Type}, OptionsSource, OptionsSource[])"/>
    ///     reads into several options types that share the root object.
    /// </summary>
    /// <param name="types">The options types.</param>
    /// <param name="title">The title of the schema.</param>
    /// <returns>
    ///     A new draft 2020-12 schema, whose root has the members and rules of every type.
    /// </returns>
    /// <exception cref="ArgumentException">
    ///     <paramref name="types"/> is empty or has a <see langword="null"/>.
    /// </exception>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="types"/> or <paramref name="title"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     A type has an invalid declaration or the types can't share the root object.
    /// </exception>
    public static JsonObject Export(
        IReadOnlyList<Type> types,
        string title)
    {
        return Export(types, title, OptionsReaderSettings.Default);
    }

    /// <summary>
    ///     Exports the schema of the documents
    ///     <see cref="OptionsReader.Read(OptionsReaderSettings, IReadOnlyList{Type}, OptionsSource, OptionsSource[])"/> reads
    ///     into several options types that share the root object, with the same settings.
    /// </summary>
    /// <param name="types">The options types.</param>
    /// <param name="title">The title of the schema.</param>
    /// <param name="settings">The settings of the read the schema describes.</param>
    /// <returns>
    ///     A new draft 2020-12 schema, whose root has the members and rules of every type.
    /// </returns>
    /// <exception cref="ArgumentException">
    ///     <paramref name="types"/> is empty or has a <see langword="null"/>.
    /// </exception>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="types"/>, <paramref name="title"/> or <paramref name="settings"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     A type has an invalid declaration or the types can't share the root object.
    /// </exception>
    public static JsonObject Export(
        IReadOnlyList<Type> types,
        string title,
        OptionsReaderSettings settings)
    {
        ArgumentNullException.ThrowIfNull(title);
        ArgumentNullException.ThrowIfNull(settings);

        return new SchemaBuilder(settings).Build(title, RootContract.Get(types, settings));
    }
}

/// <summary>
///     Builds the schema of one export, with the <c>$defs</c> of the object types it reaches.
/// </summary>
file sealed class SchemaBuilder(OptionsReaderSettings settings)
{
    private const string DraftUri = "https://json-schema.org/draft/2020-12/schema";

    // A number of an enum, with the white space around it that the reader trims.
    private const string NumberText = WhiteSpace + "[+-]?[0-9]+" + WhiteSpace;

    private const string RootProperties = "#/properties/";
    private const string SchemaKey = "$schema";

    // A rest of a colon key into a dictionary with string keys: one key of any text but the empty one, as the reader
    // takes it.
    private const string StringKeyBody = @"[\s\S]+";

    // White space around an enum name or number, which the reader trims with char.IsWhiteSpace. The class lists the
    // characters of char.IsWhiteSpace instead of \s, because \s takes U+FEFF in JavaScript, misses U+0085 there and
    // only takes ASCII under RegexOptions.ECMAScript, which .NET validators use.
    private const string WhiteSpace = @"[\t\n\v\f\r \u0085\u00A0\u1680\u2000-\u200A\u2028\u2029\u202F\u205F\u3000]*";

    private readonly Dictionary<Type, string> _defNames = [];
    private readonly JsonObject _defs = [];
    private readonly SchemaKeys _keys = settings.Json.PropertyNameCaseInsensitive ? new AnyCaseSchemaKeys() : new ExactSchemaKeys();

    public JsonObject Build(
        string title,
        RootContract contract)
    {
        JsonObject schema = new()
        {
            [SchemaKey] = DraftUri,
            ["title"] = title,
        };

        // Points the patterns of a nullable root at the first branch of its anyOf, because WithNull moves the schema there.
        var body = contract.Parts.Count > 0
            ? PartsSchema(contract)
            : contract.Root is ObjectContract section
                ? WithNull(ObjectSchema(section, isRoot: true, contract.IsNullable ? "#/anyOf/0/properties/" : RootProperties), contract.IsNullable)
                : Typed(contract.Root, [], contract.IsNullable);

        if (body is JsonObject bodyObject)
        {
            foreach (var (key, value) in bodyObject.ToList())
            {
                _ = bodyObject.Remove(key);
                schema[key] = value;
            }
        }

        if (_defs.Count > 0)
        {
            schema["$defs"] = _defs;
        }

        return schema;
    }

    private static JsonObject Combine(List<JsonNode> parts)
    {
        if (parts.Count == 1)
        {
            return parts[0] as JsonObject ?? [];
        }

        return new() { ["allOf"] = new JsonArray([.. parts]) };
    }

    private static JsonNode WithNull(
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

    private static JsonObject IntegerSchema(IntegerContract integer)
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

    // A float takes every number that reads as a double below the midpoint between float.MaxValue and 2^128, as the
    // reader does, and that midpoint is a double.
    private static JsonObject FloatSchema(FloatContract number)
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

    private static JsonObject DecimalSchema()
    {
        return new()
        {
            ["type"] = "number",
            ["minimum"] = NumberNode("-79228162514264337593543950335"),
            ["maximum"] = NumberNode("79228162514264337593543950335"),
        };
    }

    private static JsonNode AnySchema(AnyKind kind)
    {
        return kind switch
        {
            AnyKind.Object => new JsonObject { ["type"] = "object" },
            AnyKind.Array => new JsonObject { ["type"] = "array" },
            AnyKind.Value => new JsonObject { ["type"] = new JsonArray("string", "number", "boolean") },
            _ => true,
        };
    }

    // A converter of the author reads whatever it reads, so the schema takes any value. Every other leaf is a string
    // of the form the reader checks, written here instead of taken from JsonSchemaExporter, whose output differs
    // between the versions of System.Text.Json.
    private static JsonNode LeafSchema(LeafContract leaf)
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

    // Returns the schema of an enum value. Its enum lists the names and aliases for an editor to complete. Its pattern
    // takes them and the C# names in any ASCII letter case, joined by commas with white space around them, as the reader
    // takes them. When the settings take numbers, it also takes a string of a whole number with white space around it
    // and a JSON number of the underlying type.
    private static JsonObject ChoiceSchema(ChoiceNames names)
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
    private static IEnumerable<JsonNode> ChoiceValueSchemas(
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

    // Returns the pattern of a list of enum members in 1 string, separated by commas, with white space around each member
    // and an optional comma at the end.
    private static string NamesText(ChoiceNames names)
    {
        string namePattern = "(?:" + AnyCaseAlternation(names.MatchedNames) + ")" + WhiteSpace;

        return WhiteSpace + namePattern + "(?:," + WhiteSpace + namePattern + ")*(?:," + WhiteSpace + ")?";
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

    // The rest of a colon key into a dictionary, which the reader reads as one key of the dictionary.
    private static string KeyBody(TypeContract key)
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

    private static List<JsonNode> RuleParts(IReadOnlyList<ValueRule> rules)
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

    // Writes the number as the text it has, so a bound is exactly what the author declared and what the reader
    // compares against, on every framework.
    private static JsonNode NumberNode(string text)
    {
        return JsonNode.Parse(text)!;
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

    private static JsonObject CountPart(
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

    // The default of a bool, number, string or plain enum member, as a new instance has it.
    private static JsonNode? DefaultOf(
        MemberContract member,
        object? instance)
    {
        if (instance is null || member.IsPopulated || member.Property.Get is not { } get)
        {
            return null;
        }

        return get(instance) is { } value ? ContractWriter.WriteScalar(value, member.Type) : null;
    }

    private static bool TakesColonKeys(
        MemberContract member,
        HashSet<Type> entered)
    {
        return member.Type is DictionaryContract || (member.Type is ObjectContract section && !entered.Contains(section.Type));
    }

    // Matches a document that has a key starting with the prefix, which a colon key into a section or a dictionary has.
    private JsonObject HasKeyStartingWith(string prefix)
    {
        return new() { ["not"] = NoKeyStartingWith(prefix) };
    }

    // Matches a document without a key that starts with the prefix.
    private JsonObject NoKeyStartingWith(string prefix)
    {
        return new() { ["propertyNames"] = new JsonObject { ["not"] = new JsonObject { ["pattern"] = "^" + _keys.Pattern(prefix) } } };
    }

    // Matches a document that sets the member: its key, or a colon key into it.
    private JsonObject Presence(
        string key,
        MemberContract member,
        bool notNull,
        HashSet<Type> entered)
    {
        var direct = _keys.Presence(key, notNull);

        return TakesColonKeys(member, entered)
            ? new() { ["anyOf"] = new JsonArray(direct, HasKeyStartingWith(key + ":")) }
            : direct;
    }

    // The value of the decider that makes a [RequiredWhen] member required.
    private static JsonObject DeciderMatch(RequiredWhenRule rule)
    {
        return rule.Decider.Type switch
        {
            ChoiceContract choice => new()
            {
                ["anyOf"] = new JsonArray([.. rule.Values.SelectMany(value => ChoiceValueSchemas(choice.Names, (ulong)value))]),
            },
            _ => new()
            {
                ["enum"] = new JsonArray([.. rule.Values.Select(static value => value is bool flag ? (JsonNode)flag : (JsonNode)(string)value)]),
            },
        };
    }

    // Builds the root schema of several types from the properties, required members and rules of each. It takes an
    // unknown key when every type drops it, like the reader.
    private JsonObject PartsSchema(RootContract contract)
    {
        var combined = (ObjectContract)contract.Root;
        JsonObject properties = new() { [SchemaKey] = new JsonObject { ["type"] = "string" } };
        JsonObject patternProperties = [];
        JsonArray required = [];
        JsonArray rules = [];

        foreach (var part in contract.Parts)
        {
            var schema = ObjectSchema((ObjectContract)part.Root, isRoot: false, RootProperties);

            MoveInto(schema["properties"], properties);
            MoveInto(schema["patternProperties"], patternProperties);
            MoveInto(schema["required"], required);
            MoveInto(schema["allOf"], rules);
        }

        JsonObject union = new() { ["type"] = "object", ["properties"] = properties };

        if (patternProperties.Count > 0)
        {
            union["patternProperties"] = patternProperties;
        }

        if (required.Count > 0)
        {
            union["required"] = required;
        }

        if (combined.IsOpen && combined.Members.Count > 0)
        {
            union["propertyNames"] = OpenPropertyNames(combined, properties, patternProperties);
        }

        union["additionalProperties"] = combined.IsOpen;

        if (rules.Count > 0)
        {
            union["allOf"] = rules;
        }

        return union;
    }

    // Moves the entries of a node into another, since a node belongs to one parent at a time.
    private static void MoveInto(
        JsonNode? source,
        JsonNode destination)
    {
        switch (source, destination)
        {
            case (JsonObject from, JsonObject to):
            {
                foreach (var (key, value) in from.ToList())
                {
                    _ = from.Remove(key);
                    to[key] = value;
                }

                break;
            }
            case (JsonArray from, JsonArray to):
            {
                foreach (var item in from.ToList())
                {
                    _ = from.Remove(item);
                    to.Add(item);
                }

                break;
            }
        }
    }

    // Refers to the entry of a section or a recursive collection in $defs, which is built on first use.
    private JsonObject Ref(TypeContract contract)
    {
        if (!_defNames.TryGetValue(contract.Type, out string? name))
        {
            string baseName = TypeNames.DefinitionName(contract.Type);
            name = baseName;

            for (int number = 2; _defs.ContainsKey(name); number++)
            {
                name = baseName + number;
            }

            // The name is taken before the type is built, so a recursive type refers to its own entry.
            _defNames.Add(contract.Type, name);
            _defs[name] = null;
            _defs[name] = contract switch
            {
                ObjectContract section => ObjectSchema(section, isRoot: false, "#/$defs/" + name + "/properties/"),
                ListContract list => ListSchema(list, []),
                _ => DictionarySchema((DictionaryContract)contract, []),
            };
        }

        return new() { ["$ref"] = "#/$defs/" + name };
    }

    // The schema of a value of the type, with the item rules on its innermost values.
    private JsonNode Typed(
        TypeContract type,
        IReadOnlyList<ValueRule> itemRules,
        bool isNullable)
    {
        var schema = type switch
        {
            ObjectContract or CollectionContract { IsRecursive: true } => Ref(type),
            ListContract list => ListSchema(list, itemRules),
            DictionaryContract dictionary => DictionarySchema(dictionary, itemRules),
            IntegerContract integer => IntegerSchema(integer),
            FloatContract number => FloatSchema(number),
            DecimalContract => DecimalSchema(),
            BoolContract => new JsonObject { ["type"] = "boolean" },
            StringContract => new JsonObject { ["type"] = "string" },
            ChoiceContract { Names.IsFlags: true } choice => new JsonObject
            {
                ["anyOf"] = new JsonArray(new JsonObject { ["type"] = "array", ["items"] = ChoiceSchema(choice.Names) }, ChoiceSchema(choice.Names)),
            },
            ChoiceContract choice => ChoiceSchema(choice.Names),
            LeafContract leaf => LeafSchema(leaf),
            AnyContract any => AnySchema(any.Kind),
            _ => true,
        };

        // A value of any kind, as an untyped member or a converter takes it, is null only when the member takes null.
        if (schema is JsonValue && !isNullable)
        {
            schema = new JsonObject { ["not"] = new JsonObject { ["type"] = "null" } };
        }

        if (type is not (ListContract or DictionaryContract) && itemRules.Count > 0)
        {
            schema = Combine([schema, .. RuleParts(itemRules)]);
        }

        return WithNull(schema, isNullable);
    }

    private JsonObject ListSchema(
        ListContract list,
        IReadOnlyList<ValueRule> itemRules)
    {
        return new() { ["type"] = "array", ["items"] = Typed(list.Item, itemRules, list.ItemIsNullable) };
    }

    private JsonObject DictionarySchema(
        DictionaryContract dictionary,
        IReadOnlyList<ValueRule> itemRules)
    {
        JsonObject schema = new()
        {
            ["type"] = "object",
            ["additionalProperties"] = Typed(dictionary.Value, itemRules, dictionary.ValueIsNullable),
        };

        switch (dictionary.Key)
        {
            case IntegerContract or SerializerKeyContract { Form.Pattern: not null }:
            {
                schema["propertyNames"] = new JsonObject { ["pattern"] = "^" + KeyBody(dictionary.Key) + "$" };
                break;
            }
            case ChoiceContract choice:
            {
                // Lists every name and alias for an editor to complete. The pattern takes every spelling the reader takes.
                schema["propertyNames"] = new JsonObject
                {
                    ["anyOf"] = new JsonArray(
                        new JsonObject { ["enum"] = new JsonArray([.. choice.Names.Names.Select(static name => (JsonNode)name)]) },
                        new JsonObject { ["type"] = "string", ["pattern"] = "^" + KeyBody(choice) + "$" }),
                };
                break;
            }
        }

        return schema;
    }

    private JsonObject MemberSchema(
        MemberContract member,
        object? instance)
    {
        List<JsonNode> parts = [Typed(member.Type, member.ItemRules, member.IsNullable)];

        foreach (var rule in member.CountRules)
        {
            parts.Add(CountPart(rule, member.Type));
        }

        if (member.Required is { } required)
        {
            parts.Add(new JsonObject { ["not"] = new JsonObject { ["type"] = "null" } });

            // [Required] takes a string with at least one character that isn't U+0020 or U+0009 to U+000D.
            if (member.Type is StringContract && !required.AllowEmptyStrings)
            {
                parts.Add(new JsonObject { ["pattern"] = "[^\\t-\\r ]" });
            }
        }

        var schema = Combine(parts);

        if (member.Description is { } description)
        {
            schema["description"] = description;
        }

        if (DefaultOf(member, instance) is { } defaultValue)
        {
            schema["default"] = defaultValue;
        }

        return schema;
    }

    // Builds the schema of a section. The patterns of any-case keys refer to its properties through the pointer.
    private JsonObject ObjectSchema(
        ObjectContract section,
        bool isRoot,
        string propertiesPointer)
    {
        JsonObject schema = new() { ["type"] = "object" };

        if (section.Description is { } description)
        {
            schema["description"] = description;
        }

        object? instance = section.TypeInfo?.CreateObject?.Invoke();
        JsonObject properties = [];
        JsonObject patternProperties = [];

        // Leaves $schema exact like in the reader, so it doesn't get a pattern.
        if (isRoot && !section.TryGetMember(SchemaKey, out _))
        {
            properties[SchemaKey] = new JsonObject { ["type"] = "string" };
        }

        foreach (var member in section.Members)
        {
            _keys.AddProperty(properties, patternProperties, member.Key, MemberSchema(member, instance), propertiesPointer);
        }

        AddColonKeys(section, [], "", properties, patternProperties, propertiesPointer);

        schema["properties"] = properties;

        if (patternProperties.Count > 0)
        {
            schema["patternProperties"] = patternProperties;
        }

        List<string> required = [];
        List<JsonNode> rules = [];
        AddObjectRules(section, "", [], required, rules);

        if (required.Count > 0)
        {
            schema["required"] = new JsonArray([.. required.Select(static key => (JsonNode)key)]);
        }

        if (section.IsOpen && section.Members.Count > 0)
        {
            schema["propertyNames"] = OpenPropertyNames(section, properties, patternProperties);
        }

        schema["additionalProperties"] = section.IsOpen;

        if (rules.Count > 0)
        {
            schema["allOf"] = new JsonArray([.. rules]);
        }

        return schema;
    }

    // An open object takes unknown keys, but a key that starts with a member's name and a colon is a colon key, which
    // the reader expands, so it has to be one of the listed colon keys or match a pattern.
    private JsonObject OpenPropertyNames(
        ObjectContract section,
        JsonObject properties,
        JsonObject patternProperties)
    {
        JsonArray choices = [new JsonObject { ["not"] = new JsonObject { ["pattern"] = "^(?:" + MemberAlternation(section) + "):" } }];
        JsonNode[] colonKeys =
        [
            .. properties
                .Select(static pair => pair.Key)
                .Where(static key => key.Contains(':', StringComparison.Ordinal))
                .Select(static key => (JsonNode)key),
        ];

        if (colonKeys.Length > 0)
        {
            choices.Add(new JsonObject { ["enum"] = new JsonArray(colonKeys) });
        }

        foreach (var (pattern, _) in patternProperties)
        {
            choices.Add(new JsonObject { ["pattern"] = pattern });
        }

        return new() { ["anyOf"] = choices };
    }

    // Returns the keys of the members as 1 alternation, each in the letter cases the reader matches.
    private string MemberAlternation(ObjectContract section)
    {
        return string.Join("|", section.Members.Select(member => _keys.Pattern(member.Key)));
    }

    // Lists the colon keys that reach into the sections and dictionaries of the object. A colon key can't enter a type
    // that's already on its path, so a recursive type ends there.
    private void AddColonKeys(
        ObjectContract section,
        HashSet<Type> entered,
        string prefix,
        JsonObject properties,
        JsonObject patternProperties,
        string propertiesPointer)
    {
        object? instance = prefix.Length == 0 ? null : section.TypeInfo?.CreateObject?.Invoke();

        foreach (var member in section.Members)
        {
            string key = prefix + member.Key;

            if (prefix.Length > 0)
            {
                _keys.AddProperty(properties, patternProperties, key, MemberSchema(member, instance), propertiesPointer);
            }

            switch (member.Type)
            {
                case ObjectContract target when !entered.Contains(target.Type):
                {
                    // Takes a rest that isn't a key of an open section, because the reader reads it as an unknown key of
                    // that section and keeps or drops it. The lookahead leaves out a rest that reaches a member, which
                    // the listed keys check. A section without members doesn't get a lookahead, because an empty alternation
                    // would leave out a rest that starts with a colon. [\s\S] leaves out an empty rest, which the reader
                    // refuses.
                    if (target.IsOpen)
                    {
                        string members = target.Members.Count > 0 ? "(?!(?:" + MemberAlternation(target) + ")(?::|$))" : "";
                        patternProperties["^" + _keys.Pattern(key) + ":" + members + @"[\s\S]"] = true;
                    }

                    AddColonKeys(target, [.. entered, target.Type], key + ":", properties, patternProperties, propertiesPointer);
                    break;
                }
                case DictionaryContract dictionary:
                {
                    string pattern = "^" + _keys.Pattern(key) + ":" + KeyBody(dictionary.Key) + "$";
                    patternProperties[pattern] = Typed(dictionary.Value, member.ItemRules, dictionary.ValueIsNullable);
                    break;
                }
            }
        }
    }

    // Adds the rules of an object whose keys start with the prefix: required members, a section set only one way,
    // [RequiredWhen] and [RequiredAnyOf]. The rules of a section that colon keys reach are lifted into the object, so
    // they apply when a key starts with the section's name and a colon.
    private void AddObjectRules(
        ObjectContract section,
        string prefix,
        HashSet<Type> entered,
        List<string> required,
        List<JsonNode> rules)
    {
        foreach (var member in section.Members)
        {
            string key = prefix + member.Key;

            if (member.IsRequired || member.Required is not null)
            {
                if (TakesColonKeys(member, entered))
                {
                    rules.Add(Presence(key, member, notNull: false, entered));
                }
                else
                {
                    _keys.AddRequired(key, required, rules);
                }
            }

            if (TakesColonKeys(member, entered))
            {
                rules.Add(new JsonObject
                {
                    ["if"] = _keys.HasKey(key),
                    ["then"] = NoKeyStartingWith(key + ":"),
                });
            }
        }

        foreach (var member in section.Members)
        {
            if (member.RequiredWhen is not { } rule)
            {
                continue;
            }

            // A decider the document leaves out has its default, so the member is required then too when the default
            // is one of the values.
            var condition = _keys.Condition(prefix + rule.Decider.Key, DeciderMatch(rule), mustBePresent: !rule.DefaultMatches);

            rules.Add(new JsonObject { ["if"] = condition, ["then"] = Presence(prefix + member.Key, member, notNull: true, entered) });
        }

        foreach (var group in section.AnyOfGroups)
        {
            JsonArray anyOf = [.. group.Select(member => (JsonNode)Presence(prefix + member.Key, member, notNull: true, entered))];
            rules.Add(new JsonObject { ["anyOf"] = anyOf });
        }

        foreach (var member in section.Members)
        {
            if (member.Type is not ObjectContract target || entered.Contains(target.Type))
            {
                continue;
            }

            string targetPrefix = prefix + member.Key + ":";
            List<string> liftedRequired = [];
            List<JsonNode> lifted = [];
            AddObjectRules(target, targetPrefix, [.. entered, target.Type], liftedRequired, lifted);

            if (liftedRequired.Count > 0)
            {
                lifted.Insert(0, new JsonObject { ["required"] = new JsonArray([.. liftedRequired.Select(static key => (JsonNode)key)]) });
            }

            if (lifted.Count > 0)
            {
                rules.Add(new JsonObject
                {
                    ["if"] = HasKeyStartingWith(targetPrefix),
                    ["then"] = new JsonObject { ["allOf"] = new JsonArray([.. lifted]) },
                });
            }
        }
    }
}

/// <summary>
///     Writes the keys of members into a schema, so the schema matches a key in the letter cases the reader matches.
/// </summary>
file abstract class SchemaKeys
{
    /// <summary>
    ///     Adds the schema of a member under its key, where the pointer leads to the properties of the object.
    /// </summary>
    public abstract void AddProperty(
        JsonObject properties,
        JsonObject patternProperties,
        string key,
        JsonNode schema,
        string propertiesPointer);

    /// <summary>
    ///     Requires the key, through the list of required keys or a rule.
    /// </summary>
    public abstract void AddRequired(
        string key,
        List<string> required,
        List<JsonNode> rules);

    /// <summary>
    ///     Returns a schema that matches an object whose value under the key matches the value schema. With
    ///     <paramref name="mustBePresent"/> set, the object also has to have the key.
    /// </summary>
    public abstract JsonObject Condition(
        string key,
        JsonNode valueSchema,
        bool mustBePresent);

    /// <summary>
    ///     Returns a schema that matches an object with the key.
    /// </summary>
    public abstract JsonObject HasKey(string key);

    /// <summary>
    ///     Returns the text of a pattern that matches the keys the reader reads as the key, without anchors.
    /// </summary>
    public abstract string Pattern(string key);

    /// <summary>
    ///     Returns a schema that matches an object with the key, whose value isn't <see langword="null"/> when
    ///     <paramref name="notNull"/> is set.
    /// </summary>
    public abstract JsonObject Presence(
        string key,
        bool notNull);

    /// <summary>
    ///     Appends a character to a pattern, with a backslash before a character that a pattern reads as syntax.
    /// </summary>
    public static void AppendEscaped(
        StringBuilder builder,
        char c)
    {
        if (c is '\\' or '^' or '$' or '.' or '|' or '?' or '*' or '+' or '(' or ')' or '[' or ']' or '{' or '}')
        {
            builder.Append('\\');
        }

        builder.Append(c);
    }

    /// <summary>
    ///     Returns the text as a pattern that matches exactly the text.
    /// </summary>
    public static string Escape(string text)
    {
        StringBuilder builder = new(text.Length);

        foreach (char c in text)
        {
            AppendEscaped(builder, c);
        }

        return builder.ToString();
    }
}

/// <summary>
///     Writes keys that match exactly, with <c>properties</c> and <c>required</c>.
/// </summary>
file sealed class ExactSchemaKeys : SchemaKeys
{
    public override void AddProperty(
        JsonObject properties,
        JsonObject patternProperties,
        string key,
        JsonNode schema,
        string propertiesPointer)
    {
        properties[key] = schema;
    }

    public override void AddRequired(
        string key,
        List<string> required,
        List<JsonNode> rules)
    {
        required.Add(key);
    }

    public override JsonObject Condition(
        string key,
        JsonNode valueSchema,
        bool mustBePresent)
    {
        JsonObject condition = new() { ["properties"] = new JsonObject { [key] = valueSchema } };

        if (mustBePresent)
        {
            condition["required"] = new JsonArray(key);
        }

        return condition;
    }

    public override JsonObject HasKey(string key)
    {
        return new() { ["required"] = new JsonArray(key) };
    }

    public override string Pattern(string key)
    {
        return Escape(key);
    }

    public override JsonObject Presence(
        string key,
        bool notNull)
    {
        var presence = HasKey(key);

        if (notNull)
        {
            presence["properties"] = new JsonObject { [key] = new JsonObject { ["not"] = new JsonObject { ["type"] = "null" } } };
        }

        return presence;
    }
}

/// <summary>
///     Writes keys that match in any letter case, by the comparer System.Text.Json matches them with.
/// </summary>
/// <remarks>
///     <para>
///         JSON Schema can't compare keys in any letter case. Its patterns don't take flags either, so each letter is a
///         class of the letters <see cref="StringComparer.OrdinalIgnoreCase"/> equates with it, such as <c>[sS]</c>.
///         A key keeps its entry in <c>properties</c> for an editor to complete. A pattern refers to that entry.
///     </para>
///     <para>
///         The classes come from the framework that exports the schema. The frameworks fold some letters outside ASCII
///         differently, so a schema exported on 1 framework can disagree with a reader on another one for such a key.
///     </para>
/// </remarks>
file sealed class AnyCaseSchemaKeys : SchemaKeys
{
    // Maps each UTF-16 unit that folds to another one to its class, without the brackets.
    private static readonly Dictionary<char, string> _classes = CreateClasses();

    public override void AddProperty(
        JsonObject properties,
        JsonObject patternProperties,
        string key,
        JsonNode schema,
        string propertiesPointer)
    {
        properties[key] = schema;
        patternProperties[Anchored(key)] = new JsonObject { ["$ref"] = propertiesPointer + PointerSegment(key) };
    }

    public override void AddRequired(
        string key,
        List<string> required,
        List<JsonNode> rules)
    {
        rules.Add(HasKey(key));
    }

    public override JsonObject Condition(
        string key,
        JsonNode valueSchema,
        bool mustBePresent)
    {
        JsonObject condition = new() { ["patternProperties"] = new JsonObject { [Anchored(key)] = valueSchema } };

        if (mustBePresent)
        {
            condition["not"] = NoKey(key);
        }

        return condition;
    }

    // Matches an object with a key that matches the pattern, by negating NoKey.
    public override JsonObject HasKey(string key)
    {
        return new() { ["not"] = NoKey(key) };
    }

    public override string Pattern(string key)
    {
        StringBuilder builder = new(key.Length * 4);

        for (int i = 0; i < key.Length; i++)
        {
            if (char.IsHighSurrogate(key[i]) && i + 1 < key.Length && char.IsLowSurrogate(key[i + 1]))
            {
                AppendPair(builder, key.Substring(i, 2));
                i++;
            }
            else if (_classes.TryGetValue(key[i], out string? letters))
            {
                builder.Append('[').Append(letters).Append(']');
            }
            else
            {
                AppendEscaped(builder, key[i]);
            }
        }

        return builder.ToString();
    }

    public override JsonObject Presence(
        string key,
        bool notNull)
    {
        var presence = HasKey(key);

        if (notNull)
        {
            presence["patternProperties"] = new JsonObject { [Anchored(key)] = new JsonObject { ["not"] = new JsonObject { ["type"] = "null" } } };
        }

        return presence;
    }

    // Appends a character outside the Basic Multilingual Plane as an alternation of its forms, because a class can't
    // take a surrogate pair in a pattern without the u flag.
    private static void AppendPair(
        StringBuilder builder,
        string pair)
    {
        List<string> forms = [];

        // Takes the small form as well, because a key in capitals has to match its small letters too.
#pragma warning disable CA1308
        foreach (string form in (string[])[pair.ToLowerInvariant(), pair.ToUpperInvariant(), pair])
#pragma warning restore CA1308
        {
            if (!forms.Contains(form) && StringComparer.OrdinalIgnoreCase.Equals(form, pair))
            {
                forms.Add(form);
            }
        }

        builder.Append(forms.Count == 1 ? pair : "(?:" + string.Join("|", forms) + ")");
    }

    // Groups the units with the comparer of the reader, because a class has to match exactly the units the reader
    // equates. The comparer equates 2 units when their upper cases are equal, so every unit is in exactly 1 group.
    private static Dictionary<char, string> CreateClasses()
    {
        Dictionary<string, List<char>> groups = [with(StringComparer.OrdinalIgnoreCase)];

        for (int unit = char.MinValue; unit <= char.MaxValue; unit++)
        {
            char c = (char)unit;

            if (char.IsSurrogate(c))
            {
                continue;
            }

            string text = char.ToString(c);

            if (!groups.TryGetValue(text, out var group))
            {
                groups.Add(text, group = []);
            }

            group.Add(c);
        }

        Dictionary<char, string> classes = [];

        foreach (var group in groups.Values)
        {
            if (group.Count == 1)
            {
                continue;
            }

            // Sorts the small letters first, as in [sS].
            group.Sort(static (left, right) => char.IsLower(left) == char.IsLower(right) ? left.CompareTo(right) : char.IsLower(left) ? -1 : 1);
            string letters = new([.. group]);

            foreach (char c in group)
            {
                classes[c] = letters;
            }
        }

        return classes;
    }

    // Escapes a key for a JSON pointer in a URI fragment: ~ and / as RFC 6901 escapes them, then the rest as section 6
    // of RFC 6901 percent-encodes it.
    private static string PointerSegment(string key)
    {
        return Uri.EscapeDataString(key.Replace("~", "~0", StringComparison.Ordinal).Replace("/", "~1", StringComparison.Ordinal));
    }

    private string Anchored(string key)
    {
        return "^" + Pattern(key) + "$";
    }

    // Matches an object where no key matches the pattern.
    private JsonObject NoKey(string key)
    {
        return new() { ["propertyNames"] = new JsonObject { ["not"] = new JsonObject { ["pattern"] = Anchored(key) } } };
    }
}
