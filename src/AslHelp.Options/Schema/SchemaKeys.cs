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
    ///     <paramref name="mustBePresent"/> set, the object also has to contain the key.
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
    ///     Creates the keys that match as the settings match a key.
    /// </summary>
    public static SchemaKeys Create(OptionsReaderSettings settings)
    {
        return settings.Json.PropertyNameCaseInsensitive ? new AnyCaseSchemaKeys() : new ExactSchemaKeys();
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
///         A pattern refers to the entry of a key in <c>properties</c>, which stays there for an editor to complete.
///     </para>
///     <para>
///         The classes come from the framework that exports the schema. The frameworks fold some letters outside ASCII
///         differently, so a schema exported on 1 framework can disagree with a reader on another framework for such a key.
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
