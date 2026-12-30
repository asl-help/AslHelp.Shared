using AslHelp.Options.Contracts;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;

namespace AslHelp.Options.Schema;

/// <summary>
///     Builds the parts of a schema that require members.
/// </summary>
internal sealed class PresenceSchema(SchemaKeys keys)
{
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

            // Also matches a document without the decider when the default of the decider is one of the values.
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
            // Lifts the rules of the section into the object, because colon keys set the members of the section there.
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

    private static JsonObject DeciderMatch(RequiredWhenRule rule)
    {
        JsonArray values = rule.Decider.Type is ChoiceContract choice
            ? [.. rule.Values.SelectMany(value => ValueSchemas.ChoiceValues(choice.Names, (ulong)value))]
            : [.. rule.Values.Select(static value => value is bool flag ? (JsonNode)flag : (JsonNode)(string)value)];

        return new() { ["enum"] = values };
    }

    private JsonObject HasKeyStartingWith(string prefix)
    {
        return new() { ["not"] = NoKeyStartingWith(prefix) };
    }

    private JsonObject NoKeyStartingWith(string prefix)
    {
        return new() { ["propertyNames"] = new JsonObject { ["not"] = new JsonObject { ["pattern"] = "^" + keys.Pattern(prefix) } } };
    }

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
