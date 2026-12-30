using System;
using System.Collections.Generic;
using System.Text;
using System.Text.Json.Nodes;

namespace AslHelp.Options.Schema;

/// <summary>
///     Writes the keys of members into a schema, so the schema matches a key in the letter cases the reader matches.
/// </summary>
internal abstract class SchemaKeys
{
    /// <summary>
    ///     Adds the schema of a member, with <paramref name="propertiesPointer"/> as the JSON pointer to
    ///     <paramref name="properties"/>.
    /// </summary>
    public abstract void AddProperty(
        JsonObject properties,
        JsonObject patternProperties,
        string key,
        JsonNode schema,
        string propertiesPointer);

    public abstract void AddRequired(
        string key,
        List<string> required,
        List<JsonNode> rules);

    /// <summary>
    ///     Returns a schema that matches an object whose value under the key matches <paramref name="valueSchema"/>, or
    ///     an object without the key unless <paramref name="mustBePresent"/> is set.
    /// </summary>
    public abstract JsonObject Condition(
        string key,
        JsonNode valueSchema,
        bool mustBePresent);

    public abstract JsonObject HasKey(string key);

    /// <summary>
    ///     Returns a pattern without anchors that matches the key in the letter cases the reader matches.
    /// </summary>
    public abstract string Pattern(string key);

    /// <summary>
    ///     Returns a schema that matches an object with the key, whose value isn't <see langword="null"/> when
    ///     <paramref name="notNull"/> is set.
    /// </summary>
    public abstract JsonObject Presence(
        string key,
        bool notNull);

    public static void AppendEscaped(
        StringBuilder builder,
        char c)
    {
        // Escapes the syntax characters of ECMA-262, because JSON Schema patterns use its syntax.
        if (c is '\\' or '^' or '$' or '.' or '|' or '?' or '*' or '+' or '(' or ')' or '[' or ']' or '{' or '}')
        {
            builder.Append('\\');
        }

        builder.Append(c);
    }

    public static SchemaKeys Create(OptionsReaderSettings settings)
    {
        return settings.Json.PropertyNameCaseInsensitive ? new AnyCaseSchemaKeys() : new ExactSchemaKeys();
    }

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
///     Matches keys in any letter case with patterns, because JSON Schema only compares keys exactly.
/// </summary>
file sealed class AnyCaseSchemaKeys : SchemaKeys
{
    // Maps each letter with several forms to all of them, such as `sS`, because JSON Schema patterns don't take flags.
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

    // Uses an alternation, because a class can't contain a surrogate pair in a pattern without the `u` flag.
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

    // Groups with the comparer of the reader, so a class matches exactly the letters that the reader equates on the
    // exporting framework.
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

            // Sorts the small letters first, as in `[sS]`.
            group.Sort(static (left, right) => char.IsLower(left) == char.IsLower(right) ? left.CompareTo(right) : char.IsLower(left) ? -1 : 1);
            string letters = new([.. group]);

            foreach (char c in group)
            {
                classes[c] = letters;
            }
        }

        return classes;
    }

    // Escapes a key for a JSON pointer in a URI fragment, as in RFC 6901, section 6.
    private static string PointerSegment(string key)
    {
        return Uri.EscapeDataString(key.Replace("~", "~0", StringComparison.Ordinal).Replace("/", "~1", StringComparison.Ordinal));
    }

    private string Anchored(string key)
    {
        return "^" + Pattern(key) + "$";
    }

    private JsonObject NoKey(string key)
    {
        return new() { ["propertyNames"] = new JsonObject { ["not"] = new JsonObject { ["pattern"] = Anchored(key) } } };
    }
}
