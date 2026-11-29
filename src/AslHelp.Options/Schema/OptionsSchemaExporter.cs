using AslHelp.Options;
using AslHelp.Options.Binding;
using System;
using System.ComponentModel;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Schema;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

namespace AslHelp.Options.Schema;

/// <summary>
///     Provides a method that exports the JSON schema of an options type.
/// </summary>
/// <remarks>
///     The schema comes from the serializer's own contract for the type, so the schema and the binder never disagree
///     about which keys exist. The exporter adds what the contract lacks: the spellings of a choice, the two spellings
///     of an <see cref="int"/>, the rules of the <see cref="OptionValidationAttribute"/> and
///     <see cref="RequiredAnyOfAttribute"/> marks, the options declared <see langword="required"/> and the colon keys
///     an options file can use.
/// </remarks>
public static class OptionsSchemaExporter
{
    // A key of two or more keys joined by colons, which the loader expands into nested sections.
    private const string ColonKeyPattern = "^[^:]+(:[^:]+)+$";

    private const string HexNumberPattern = "^-?0x[a-fA-F0-9]+$";

    private const string SchemaDraftUri = "https://json-schema.org/draft/2020-12/schema";

    private static readonly JsonSerializerOptions _strict = CreateStrictOptions();

    /// <summary>
    ///     Exports the schema of a document that binds to an options type.
    /// </summary>
    /// <param name="type">The options type the document binds to.</param>
    /// <param name="title">The title of the schema.</param>
    /// <param name="allowColonKeys">
    ///     <see langword="true"/> to let a <c>section:key</c> key set a nested option in every object of a type marked
    ///     <see cref="OptionsAttribute"/>, where <see cref="ColonKeys.Expand(JsonNode, Type)"/> expands it; otherwise,
    ///     <see langword="false"/>.
    /// </param>
    /// <returns>
    ///     The schema, opening with the draft it's written against and its title.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="type"/> or <paramref name="title"/> is <see langword="null"/>.
    /// </exception>
    /// <remarks>
    ///     The root accepts a <c>$schema</c> key, which a document points its editor at the schema with. A
    ///     <see cref="DescriptionAttribute"/> on a member becomes its <c>description</c>.
    /// </remarks>
    public static JsonObject Export(Type type, string title, bool allowColonKeys)
    {
        ArgumentNullException.ThrowIfNull(type);
        ArgumentNullException.ThrowIfNull(title);

        JsonSchemaExporterOptions exporter = new()
        {
            TreatNullObliviousAsNonNullable = true,
            TransformSchemaNode = (context, node) => Transform(context, node, allowColonKeys),
        };

        var exported = JsonSchemaExporter.GetJsonSchemaAsNode(_strict, type, exporter).AsObject();

        JsonObject schema = new()
        {
            ["$schema"] = SchemaDraftUri,
            ["title"] = title,
        };

        MoveProperties(exported, schema);
        AllowSchemaPointer(schema);

        return schema;
    }

    // Binds the way a document does, refusing a key no member takes, so the exported objects close the same way.
    private static JsonSerializerOptions CreateStrictOptions()
    {
        JsonSerializerOptions options = new(OptionsBinder.Options)
        {
            UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        };

        options.MakeReadOnly(populateMissingResolver: true);

        return options;
    }

    // Keeps the `[Description]` of a member on a node that replaces the exporter's own. A description the node already
    // has follows the member's.
    private static JsonNode Transform(JsonSchemaExporterContext context, JsonNode node, bool allowColonKeys)
    {
        return AddDescription(TransformCore(context, node, allowColonKeys), context.PropertyInfo);
    }

    private static JsonNode TransformCore(JsonSchemaExporterContext context, JsonNode node, bool allowColonKeys)
    {
        var info = context.TypeInfo;

        if (context.PropertyInfo?.CustomConverter is null && CreateConverterSchema(info.Type) is { } converted)
        {
            return converted;
        }

        // A reference points at an object already written, which has everything below it.
        if (node is not JsonObject schema || schema.ContainsKey("$ref"))
        {
            return node;
        }

        // The exporter doesn't read the converters of the grammar, so the items of a list or a dictionary that bind
        // through one are written here.
        if (info.Kind is JsonTypeInfoKind.Enumerable or JsonTypeInfoKind.Dictionary
            && CreateConverterSchema(info.ElementType!) is { } items)
        {
            schema[GetItemsKey(info.Kind)] = items;

            return schema;
        }

        if (info.Kind is not JsonTypeInfoKind.Object)
        {
            return node;
        }

        // An object with an extension data member takes any key, as the binder does.
        if (info.Properties.Any(static member => member.IsExtensionData))
        {
            schema["additionalProperties"] = true;
        }

        if (schema["properties"] is JsonObject properties)
        {
            WriteMembers(info, properties);
        }

        WriteRequired(info.Type, schema);

        // Matches where `ColonKeys.Expand` expands: every object of an options type.
        if (allowColonKeys && OptionsContract.IsOptions(info.Type))
        {
            schema["patternProperties"] = new JsonObject { [ColonKeyPattern] = true };
        }

        return schema;
    }

    // Returns the schema of a value a converter of the grammar binds, or null for any other value.
    private static JsonObject? CreateConverterSchema(Type type)
    {
        var underlying = OptionsContract.GetUnderlyingType(type);
        bool isNullable = underlying != type;
        if (HexNumberConverter.Binds(underlying))
        {
            return CreateHexNumberSchema(isNullable);
        }

        return ChoiceConverterFactory.Binds(underlying) ? CreateChoiceSchema(underlying, isNullable) : null;
    }

    private static JsonObject CreateHexNumberSchema(bool isNullable)
    {
        JsonArray spellings = [
            new JsonObject { ["type"] = "integer" },
            new JsonObject { ["type"] = "string", ["pattern"] = HexNumberPattern },
        ];

        if (isNullable)
        {
            spellings.Add(new JsonObject { ["type"] = "null" });
        }

        return new JsonObject { ["anyOf"] = spellings };
    }

    private static JsonObject CreateChoiceSchema(Type enumType, bool isNullable)
    {
        JsonArray spellings = [.. Choice.GetNames(enumType).Select(static spelling => (JsonNode)spelling)];

        if (isNullable)
        {
            spellings.Add(null);
        }

        return new JsonObject
        {
            ["type"] = isNullable ? new JsonArray("string", "null") : "string",
            ["enum"] = spellings,
            ["description"] = SR.ChoiceSchemaDescription,
        };
    }

    private static string GetItemsKey(JsonTypeInfoKind kind)
    {
        return kind is JsonTypeInfoKind.Enumerable ? "items" : "additionalProperties";
    }

    // Writes what the exporter leaves out of each member: the schema of a value a converter of the grammar binds,
    // because the exporter doesn't pass such a member to the transform, and the rules of its validation marks. A member
    // with a converter of its own has the schema `true`, which takes any value, so it's left as it is.
    private static void WriteMembers(JsonTypeInfo info, JsonObject properties)
    {
        foreach (var member in info.Properties)
        {
            if (properties[member.Name] is not JsonObject memberSchema)
            {
                continue;
            }

            if (CreateConverterSchema(member.PropertyType) is { } converted)
            {
                memberSchema = (JsonObject)AddDescription(converted, member);
                properties[member.Name] = memberSchema;
            }

            WriteRules(member, memberSchema);
        }
    }

    // Writes the rules of the validation marks of a member into its schema, or into the schema of its innermost items
    // for a list or a dictionary, where the marks apply to each item.
    private static void WriteRules(JsonPropertyInfo member, JsonObject memberSchema)
    {
        var validators = member.AttributeProvider?.GetCustomAttributes(typeof(OptionValidationAttribute), inherit: false)
            .OfType<OptionValidationAttribute>()
            .ToArray() ?? [];

        if (validators.Length == 0)
        {
            return;
        }

        var target = memberSchema;

        for (var contract = OptionsContract.GetContract(member.PropertyType);
            target is not null && contract.ItemType is { } itemType;
            contract = OptionsContract.GetContract(itemType))
        {
            target = target[GetItemsKey(contract.Kind)] as JsonObject;
        }

        if (target is null)
        {
            return;
        }

        foreach (var validator in validators)
        {
            validator.WriteSchema(target);
        }
    }

    // Lists the options declared `required` and states a `[RequiredAnyOf]` mark, the way the required check reads them.
    private static void WriteRequired(Type type, JsonObject schema)
    {
        var contract = OptionsContract.GetContract(type);
        string[] declared = [.. contract.Members.Where(static member => member.IsRequired).Select(static member => member.Key)];

        if (declared.Length > 0)
        {
            var required = schema["required"] as JsonArray ?? [];

            foreach (string key in declared)
            {
                if (!required.Any(written => written?.GetValue<string>() == key))
                {
                    required.Add(key);
                }
            }

            schema["required"] = required;
        }

        if (contract.AnyOf is { } anyOf)
        {
            schema["anyOf"] = new JsonArray([.. anyOf.Keys.Select(static key => new JsonObject { ["required"] = new JsonArray(key) })]);
        }
    }

    private static JsonNode AddDescription(JsonNode node, JsonPropertyInfo? member)
    {
        if (member?.AttributeProvider?.GetCustomAttributes(typeof(DescriptionAttribute), inherit: false)
                .FirstOrDefault() is not DescriptionAttribute { Description: { Length: > 0 } described }
            || node is not JsonObject schema)
        {
            return node;
        }

        schema["description"] = schema["description"]?.GetValue<string>() is { } written && written != described
            ? $"{described} {written}"
            : described;

        return schema;
    }

    // Moves every key of one object into another, since a node belongs to one parent at a time.
    private static void MoveProperties(JsonObject source, JsonObject destination)
    {
        foreach (var pair in source.ToList())
        {
            _ = source.Remove(pair.Key);
            destination[pair.Key] = pair.Value;
        }
    }

    // Accepts the `$schema` key at the root, because a document points its editor at the schema with it and the
    // binder takes it as an envelope key.
    private static void AllowSchemaPointer(JsonObject schema)
    {
        if (schema["properties"] is not JsonObject properties)
        {
            return;
        }

        JsonObject withPointer = new() { ["$schema"] = new JsonObject { ["type"] = "string" } };

        foreach (var (key, value) in properties.ToArray())
        {
            _ = properties.Remove(key);
            withPointer[key] = value;
        }

        schema["properties"] = withPointer;
    }
}
