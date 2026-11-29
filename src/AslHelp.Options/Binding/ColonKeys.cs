using AslHelp.Options;
using System;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization.Metadata;

namespace AslHelp.Options.Binding;

/// <summary>
///     Provides a method that expands colon keys, where <c>"a:b": v</c> is short for <c>"a": { "b": v }</c>.
/// </summary>
/// <remarks>
///     A colon key sets one nested option without opening the objects above it. The separator is the one
///     Microsoft.Extensions.Configuration uses for configuration paths. The expansion runs once over a whole document
///     before anything binds, so no binder ever sees a colon. It follows the options type: every object of a type
///     marked <see cref="OptionsAttribute"/> takes colon keys, also as an item of a list or as a value of a dictionary,
///     but the keys of a dictionary stay as they are, since a key such as <c>C:\Games</c> names an entry rather than a
///     path. An expanded key merges into a sibling that spells the objects out.
/// </remarks>
public static class ColonKeys
{
    // The deepest a document nests, which is the default the serializer reads and writes a document with.
    private const int MaxDepth = 64;

    /// <summary>
    ///     Expands every colon key in a node that binds to an options type and in the nodes below it.
    /// </summary>
    /// <param name="node">The node to expand in place.</param>
    /// <param name="type">The options type the node binds to.</param>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="type"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="JsonException">
    ///     A colon key reaches through a value that isn't an object.
    ///     <para>-or-</para>
    ///     A colon key sets a value another key already sets, because a value set in two places is a mistake.
    ///     <para>-or-</para>
    ///     A colon key is missing a name before or after a colon.
    ///     <para>-or-</para>
    ///     A colon key or the expanded document nests deeper than 64 levels.
    /// </exception>
    public static void Expand(JsonNode? node, Type type)
    {
        ArgumentNullException.ThrowIfNull(type);

        ExpandValue(node, OptionsContract.GetContract(type), depth: 0);
    }

    // Expands an object of an options type, or descends through a list or a dictionary to the objects it holds.
    private static void ExpandValue(JsonNode? node, TypeContract contract, int depth)
    {
        if (depth > MaxDepth)
        {
            throw new JsonException(SR.FormatDocumentTooDeep(MaxDepth));
        }

        if (contract.IsOptions)
        {
            if (node is JsonObject options)
            {
                ExpandObject(options, contract, depth);
            }

            return;
        }

        if (!contract.HoldsOptions)
        {
            return;
        }

        var itemContract = OptionsContract.GetContract(contract.ItemType!);

        switch (contract.Kind, node)
        {
            case (JsonTypeInfoKind.Enumerable, JsonArray items):
            {
                foreach (var item in items)
                {
                    ExpandValue(item, itemContract, depth + 1);
                }

                break;
            }
            case (JsonTypeInfoKind.Dictionary, JsonObject entries):
            {
                foreach (var entry in entries)
                {
                    ExpandValue(entry.Value, itemContract, depth + 1);
                }

                break;
            }
        }
    }

    private static void ExpandObject(JsonObject parent, TypeContract contract, int depth)
    {
        // Expanding mutates `parent`, so the loop iterates over a copy.
        foreach (var property in parent.Where(static property => property.Key.Contains(':', StringComparison.Ordinal)).ToArray())
        {
            _ = parent.Remove(property.Key);
            Insert(parent, contract, property.Key, property.Value);
        }

        foreach (var member in contract.Members)
        {
            if (!member.HasCustomConverter && parent.TryGetPropertyValue(member.Key, out var child))
            {
                ExpandValue(child, OptionsContract.GetContract(member.Type), depth + 1);
            }
        }
    }

    // Splits a key at its colons for as long as each name opens an options object. A name no member takes keeps
    // splitting, so the binder refuses that name.
    private static void Insert(JsonObject parent, TypeContract? contract, string key, JsonNode? value)
    {
        int start = 0;

        // Counts the name being split and at least one after it.
        for (int names = 2; ; names++)
        {
            if (names > MaxDepth)
            {
                throw new JsonException(SR.FormatColonKeyTooDeep(key, MaxDepth));
            }

            int colon = key.IndexOf(':', start, StringComparison.Ordinal);
            string name = key[start..colon];
            start = colon + 1;

            if (name.Length == 0 || start == key.Length)
            {
                throw new JsonException(SR.FormatColonKeyMissingName(key));
            }

            TypeContract? below = null;

            if (contract is not null && contract.MembersByKey.TryGetValue(name, out var member))
            {
                below = OptionsContract.GetContract(member.Type);

                if (member.HasCustomConverter || (!below.IsOptions && below.Kind is not JsonTypeInfoKind.Dictionary))
                {
                    throw new JsonException(SR.FormatColonKeyParentNotObject(key, name));
                }
            }

            parent = GetOrAddObject(parent, key, name);

            // Sets the last name, or the rest of a key that reaches a dictionary, which is one key of the dictionary.
            if (below is { IsOptions: false } || key.IndexOf(':', start, StringComparison.Ordinal) < 0)
            {
                Set(parent, key, name, key[start..], value);
                return;
            }

            contract = below;
        }
    }

    private static JsonObject GetOrAddObject(JsonObject parent, string key, string name)
    {
        if (!parent.TryGetPropertyValue(name, out var below))
        {
            below = new JsonObject();
            parent[name] = below;
        }

        return below as JsonObject ?? throw new JsonException(SR.FormatColonKeyParentNotObject(key, name));
    }

    private static void Set(JsonObject parent, string key, string parentName, string name, JsonNode? value)
    {
        if (parent.ContainsKey(name))
        {
            throw new JsonException(SR.FormatColonKeyConflict(key, name, parentName));
        }

        // The value left its old parent when its key was removed, so it moves without a copy.
        parent[name] = value;
    }
}
