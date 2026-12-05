using AslHelp.Options.Contracts;
using AslHelp.Options.Reading;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;

namespace AslHelp.Options.Schema;

/// <summary>
///     Builds the schema of one export, with the <c>$defs</c> of the object types it reaches.
/// </summary>
internal sealed class SchemaBuilder(OptionsReaderSettings settings)
{
    private const string DraftUri = "https://json-schema.org/draft/2020-12/schema";

    private const string RootProperties = "#/properties/";
    private const string SchemaKey = "$schema";

    private readonly Dictionary<Type, string> _defNames = [];
    private readonly JsonObject _defs = [];
    private readonly SchemaKeys _keys = SchemaKeys.Create(settings);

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
                ? ValueSchemaFactory.WithNull(
                    ObjectSchema(section, isRoot: true, contract.IsNullable ? "#/anyOf/0/properties/" : RootProperties),
                    contract.IsNullable)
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
                    string pattern = "^" + _keys.Pattern(key) + ":" + ValueSchemaFactory.KeyBody(dictionary.Key) + "$";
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

    // The value of the decider that makes a [RequiredWhen] member required.
    private static JsonObject DeciderMatch(RequiredWhenRule rule)
    {
        return rule.Decider.Type switch
        {
            ChoiceContract choice => new()
            {
                ["anyOf"] = new JsonArray([.. rule.Values.SelectMany(value => ValueSchemaFactory.ChoiceValueSchemas(choice.Names, (ulong)value))]),
            },
            _ => new()
            {
                ["enum"] = new JsonArray([.. rule.Values.Select(static value => value is bool flag ? (JsonNode)flag : (JsonNode)(string)value)]),
            },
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
                schema["propertyNames"] = new JsonObject { ["pattern"] = "^" + ValueSchemaFactory.KeyBody(dictionary.Key) + "$" };
                break;
            }
            case ChoiceContract choice:
            {
                // Lists every name and alias for an editor to complete. The pattern takes every spelling the reader takes.
                schema["propertyNames"] = new JsonObject
                {
                    ["anyOf"] = new JsonArray(
                        new JsonObject { ["enum"] = new JsonArray([.. choice.Names.Names.Select(static name => (JsonNode)name)]) },
                        new JsonObject { ["type"] = "string", ["pattern"] = "^" + ValueSchemaFactory.KeyBody(choice) + "$" }),
                };
                break;
            }
        }

        return schema;
    }

    // Matches a document that has a key starting with the prefix, which a colon key into a section or a dictionary has.
    private JsonObject HasKeyStartingWith(string prefix)
    {
        return new() { ["not"] = NoKeyStartingWith(prefix) };
    }

    private JsonObject ListSchema(
        ListContract list,
        IReadOnlyList<ValueRule> itemRules)
    {
        return new() { ["type"] = "array", ["items"] = Typed(list.Item, itemRules, list.ItemIsNullable) };
    }

    // Returns the keys of the members as 1 alternation, each in the letter cases the reader matches.
    private string MemberAlternation(ObjectContract section)
    {
        return string.Join("|", section.Members.Select(member => _keys.Pattern(member.Key)));
    }

    private JsonObject MemberSchema(
        MemberContract member,
        object? instance)
    {
        List<JsonNode> parts = [Typed(member.Type, member.ItemRules, member.IsNullable)];

        foreach (var rule in member.CountRules)
        {
            parts.Add(ValueSchemaFactory.CountPart(rule, member.Type));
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

        var schema = ValueSchemaFactory.Combine(parts);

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

    // Matches a document without a key that starts with the prefix.
    private JsonObject NoKeyStartingWith(string prefix)
    {
        return new() { ["propertyNames"] = new JsonObject { ["not"] = new JsonObject { ["pattern"] = "^" + _keys.Pattern(prefix) } } };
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

    private static bool TakesColonKeys(
        MemberContract member,
        HashSet<Type> entered)
    {
        return member.Type is DictionaryContract || (member.Type is ObjectContract section && !entered.Contains(section.Type));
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
            IntegerContract integer => ValueSchemaFactory.IntegerSchema(integer),
            FloatContract number => ValueSchemaFactory.FloatSchema(number),
            DecimalContract => ValueSchemaFactory.DecimalSchema(),
            BoolContract => new JsonObject { ["type"] = "boolean" },
            StringContract => new JsonObject { ["type"] = "string" },
            ChoiceContract { Names.IsFlags: true } choice => new JsonObject
            {
                ["anyOf"] = new JsonArray(
                    new JsonObject { ["type"] = "array", ["items"] = ValueSchemaFactory.ChoiceSchema(choice.Names) },
                    ValueSchemaFactory.ChoiceSchema(choice.Names)),
            },
            ChoiceContract choice => ValueSchemaFactory.ChoiceSchema(choice.Names),
            LeafContract leaf => ValueSchemaFactory.LeafSchema(leaf),
            AnyContract any => ValueSchemaFactory.AnySchema(any.Kind),
            _ => true,
        };

        // A value of any kind, as an untyped member or a converter takes it, is null only when the member takes null.
        if (schema is JsonValue && !isNullable)
        {
            schema = new JsonObject { ["not"] = new JsonObject { ["type"] = "null" } };
        }

        if (type is not (ListContract or DictionaryContract) && itemRules.Count > 0)
        {
            schema = ValueSchemaFactory.Combine([schema, .. ValueSchemaFactory.RuleParts(itemRules)]);
        }

        return ValueSchemaFactory.WithNull(schema, isNullable);
    }
}
