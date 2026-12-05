using AslHelp.Options.Contracts;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;

namespace AslHelp.Options.Schema;

/// <summary>
///     Builds the parts of a schema that require members: required members, a section set only one way,
///     <see cref="RequiredWhenAttribute"/> and <see cref="RequiredAnyOfAttribute"/>.
/// </summary>
/// <param name="keys">The keys of the schema, which match the keys the reader matches.</param>
internal sealed class PresenceSchema(SchemaKeys keys)
{
    /// <summary>
    ///     Adds the rules of an object whose keys start with the prefix.
    /// </summary>
    /// <param name="section">The contract of the object.</param>
    /// <param name="prefix">The start of every key, empty for the object itself or a colon key prefix for a section in it.</param>
    /// <param name="entered">The types on the path of the colon keys, which a colon key can't enter again.</param>
    /// <param name="required">The list that takes the keys that are always required.</param>
    /// <param name="rules">The list to add every other rule to.</param>
    /// <remarks>
    ///     The rules of a section that colon keys reach are lifted into the object, so they apply when a key starts with
    ///     the name of the section and a colon.
    /// </remarks>
    public void AddObjectRules(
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
                    keys.AddRequired(key, required, rules);
                }
            }

            if (TakesColonKeys(member, entered))
            {
                rules.Add(new JsonObject
                {
                    ["if"] = keys.HasKey(key),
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
            var condition = keys.Condition(prefix + rule.Decider.Key, DeciderMatch(rule), mustBePresent: !rule.DefaultMatches);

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

    // The value of the decider that makes a [RequiredWhen] member required.
    private static JsonObject DeciderMatch(RequiredWhenRule rule)
    {
        return rule.Decider.Type switch
        {
            ChoiceContract choice => new()
            {
                ["anyOf"] = new JsonArray([.. rule.Values.SelectMany(value => ValueSchemas.ChoiceValues(choice.Names, (ulong)value))]),
            },
            _ => new()
            {
                ["enum"] = new JsonArray([.. rule.Values.Select(static value => value is bool flag ? (JsonNode)flag : (JsonNode)(string)value)]),
            },
        };
    }

    // Matches a document that has a key starting with the prefix, which a colon key into a section or a dictionary has.
    private JsonObject HasKeyStartingWith(string prefix)
    {
        return new() { ["not"] = NoKeyStartingWith(prefix) };
    }

    // Matches a document without a key that starts with the prefix.
    private JsonObject NoKeyStartingWith(string prefix)
    {
        return new() { ["propertyNames"] = new JsonObject { ["not"] = new JsonObject { ["pattern"] = "^" + keys.Pattern(prefix) } } };
    }

    // Matches a document that sets the member through its key or through a colon key into it.
    private JsonObject Presence(
        string key,
        MemberContract member,
        bool notNull,
        HashSet<Type> entered)
    {
        var direct = keys.Presence(key, notNull);

        return TakesColonKeys(member, entered)
            ? new() { ["anyOf"] = new JsonArray(direct, HasKeyStartingWith(key + ":")) }
            : direct;
    }

    private static bool TakesColonKeys(
        MemberContract member,
        HashSet<Type> entered)
    {
        return member.Type is DictionaryContract || (member.Type is ObjectContract section && !entered.Contains(section.Type));
    }
}
