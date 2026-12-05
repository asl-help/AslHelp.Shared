using AslHelp.Options.Contracts;
using AslHelp.Options.Errors;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace AslHelp.Options.Reading;

/// <summary>
///     One key of an object during the pass: its value and its place in the source.
/// </summary>
/// <param name="Key">The key, or the rest of a colon key after the names the pass has followed already.</param>
/// <param name="RawKey">The key as the source writes it, for the messages of colon keys.</param>
/// <param name="KeyPath">The path of the key as the source writes it, for the errors of colon keys.</param>
/// <param name="Value">The value.</param>
/// <param name="Place">Where the property sits in the source.</param>
/// <param name="Source">The index of the source the key is in.</param>
internal readonly record struct Entry(
    string Key,
    string RawKey,
    OptionsPath KeyPath,
    JsonElement Value,
    SourcePlace Place,
    int Source)
{
    /// <summary>
    ///     The types a colon key has entered on its way to this entry, which it can't enter again.
    /// </summary>
    public HashSet<Type>? ColonEntered { get; init; }

    /// <summary>
    ///     Whether the entry is the rest of a colon key, which sets a member of the section instead of the section itself.
    /// </summary>
    public bool IsColon { get; init; }
}

/// <summary>
///     An error with the source and the token it points at.
/// </summary>
/// <remarks>
///     <see cref="IsAbsence"/> marks an error about a member that no source sets, so there's no single source to point
///     at.
/// </remarks>
internal readonly record struct PlacedError(
    OptionsError Error,
    int Source,
    SourcePlace Place,
    PlaceToken Token,
    bool IsAbsence);

/// <summary>
///     The place an error points at. For an object, that's the object's opening token or the colon key that made it.
/// </summary>
internal readonly record struct Anchor(
    int Source,
    SourcePlace Place,
    PlaceToken Token);

/// <summary>
///     Checks a document against a contract, collects every error and writes the document that STJ binds.
/// </summary>
/// <remarks>
///     <para>
///         The pass decides everything, so System.Text.Json gets a document without choices left: integers as plain
///         numbers, enums as their underlying numbers, colon keys spelled out as sections and dictionary keys in
///         their canonical form. A dictionary key of a type that System.Text.Json reads itself stays as the source
///         spells it. An error only ends the check of its own value. The pass continues with the rest.
///     </para>
///     <para>
///         What the pass writes only matters when it found no error, so the writer skips its own validation.
///     </para>
/// </remarks>
internal sealed class DocumentChecker
{
    /// <param name="writer">The writer of the normalized document.</param>
    /// <param name="settings">
    ///     The settings with the depth limit, the handling of repeated keys and the bind options that bind a value for its
    ///     validation attributes.
    /// </param>
    /// <param name="sourceCount">The number of sources of the read.</param>
    /// <param name="textSources">The indexes of the text sources, whose errors talk about text instead of JSON.</param>
    public DocumentChecker(
        Utf8JsonWriter writer,
        OptionsReaderSettings settings,
        int sourceCount,
        IReadOnlyCollection<int> textSources)
    {
        Context = new(writer, settings, sourceCount, textSources);
    }

    /// <summary>
    ///     The state of the check, which the checkers of sections and values share.
    /// </summary>
    public CheckContext Context { get; }

    public IReadOnlyList<PlacedError> Errors => Context.Errors;

    /// <summary>
    ///     Gets or sets the map that the pass fills with the place of the value of each path it checks, or
    ///     <see langword="null"/> to skip it.
    /// </summary>
    /// <remarks>
    ///     The pass checks the values of a path in source order, so each path maps to the value that the bind takes. The
    ///     index of an item of a populated list counts the items that the list starts with.
    /// </remarks>
    public Dictionary<string, Anchor>? Places
    {
        get => Context.Places;
        init => Context.Places = value;
    }

    /// <summary>
    ///     Checks the documents of every source as one merged document and writes the normalized form of it.
    /// </summary>
    /// <param name="roots">The root of each source, in source order, or <see langword="null"/> for a source that isn't JSON.</param>
    /// <param name="root">The contract of the root.</param>
    /// <param name="isNullable">Whether the root may be <see langword="null"/>.</param>
    /// <remarks>
    ///     The sources that parsed are checked when another one didn't, so the read still reports their problems. A
    ///     member the broken source may set can't be called missing then, so the rules about presence are skipped.
    /// </remarks>
    public void CheckDocument(
        IReadOnlyList<JsonElement?> roots,
        TypeContract root,
        bool isNullable)
    {
        List<Entry> values = [];

        for (int source = 0; source < roots.Count; source++)
        {
            if (roots[source] is { } element)
            {
                values.Add(new("", "", OptionsPath.Document, element, SourcePlace.Document, source));
            }
            else
            {
                Context.ChecksPresence = false;
            }
        }

        if (values.Count > 0)
        {
            CheckSlot(values, root, isNullable, ValueRules.None, member: null, OptionsPath.Document, depth: 0, isRoot: true);
        }
    }

    // Checks the values of one place from every source. A section or a dictionary merges the values after the last
    // null. A populated list adds the values of the last source. Anything else takes the last value. A later value of
    // the same source replaces an earlier value, as a later source does. A populated section is filled into the start
    // object, when there is one.
    public void CheckSlot(
        List<Entry> values,
        TypeContract type,
        bool isNullable,
        ValueRules rules,
        MemberContract? member,
        OptionsPath path,
        int depth,
        bool isRoot = false,
        object? start = null)
    {
        var context = Context;

        if (values.Count > 1)
        {
            values = CheckReplaced(values, type, isNullable, rules, member, path, depth, out bool clears);

            // Writes the null before the values after it, because System.Text.Json sets a populated member to null and
            // then fills a new object.
            if (clears)
            {
                start = null;
                context.Writer.WriteNullValue();
                context.Writer.WritePropertyName(member!.Key);
            }
        }

        var last = values[^1];

        if (type is not (ObjectContract or DictionaryContract) || IsNull(last))
        {
            // Counts the items of a populated list from the index they get in the bound list when the pass notes places,
            // because the bound list starts with the items of the start object and adds the items of every occurrence.
            // Errors keep the index in the document.
            int firstItem = type is ListContract && start is IEnumerable items ? items.Cast<object?>().Count() : 0;

            // Writes the key again before each later value of a populated list, because System.Text.Json adds the items
            // of every occurrence. Only a populated list keeps more than 1 value here.
            for (int i = 0; i < values.Count - 1; i++)
            {
                CheckSingle(values[i], type, isNullable, rules, member, path, depth, firstItem);
                context.Writer.WritePropertyName(member!.Key);

                if (context.Places is not null && values[i].Value.ValueKind == JsonValueKind.Array)
                {
                    firstItem += values[i].Value.GetArrayLength();
                }
            }

            CheckSingle(last, type, isNullable, rules, member, path, depth, firstItem);
            return;
        }

        var token = last.IsColon ? PlaceToken.Key : PlaceToken.Value;
        context.NotePlace(path, last.Source, last.Place, token);

        if (member is not { AttributeRules.Count: > 0 })
        {
            CheckMerged(values, type, rules, path, depth, isRoot, start);
            return;
        }

        // The other validation attributes check the merged value, like [Required].
        var merged = values;

        AttributeRunner.CheckWithAttributes(
            context,
            member,
            path,
            last.Source,
            last.Place,
            token,
            () => CheckMerged(merged, type, rules, path, depth, isRoot, start));
    }

    // Merges the entries of every source by key. An entry that a later source sets again replaces the earlier one. A key
    // that 1 source sets twice is a duplicate when AllowDuplicateProperties is off. The keys compare after their
    // conversion with Equals, as System.Text.Json compares the keys it adds to a dictionary.
    private void CheckDictionary(
        List<Entry> entries,
        DictionaryContract dictionary,
        ValueRules rules,
        OptionsPath path,
        Anchor anchor,
        int depth)
    {
        var context = Context;
        Dictionary<object, List<Entry>> slots = [];
        List<object> keys = [];

        foreach (var entry in entries)
        {
            context.Source = entry.Source;
            var entryPath = path.Append(entry.Key);

            if (ScalarChecker.NormalizeKey(context, entry, dictionary.Key, path, entryPath) is not { } key)
            {
                continue;
            }

            if (!slots.TryGetValue(key, out var slot))
            {
                slots.Add(key, slot = []);
                keys.Add(key);
            }
            else if (!context.AllowsDuplicateKeys && slot[^1].Source == entry.Source)
            {
                context.Report(OptionsError.DuplicateKey(entryPath.ToString()), entry.Place, PlaceToken.Key);
                continue;
            }

            // The rest of a colon key is one dictionary key, so its value is the entry's whole value.
            slot.Add(entry with { IsColon = false, ColonEntered = null });
        }

        context.Writer.WriteStartObject();

        foreach (object key in keys)
        {
            var slot = slots[key];

            // Writes a key of another type as the source spells it, because System.Text.Json reads that text back as
            // the same key.
            context.Writer.WritePropertyName(dictionary.Key is SerializerKeyContract ? slot[0].Key : (string)key);
            CheckSlot(slot, dictionary.Value, dictionary.ValueIsNullable, rules.ForItems(), member: null, path.Append(slot[0].Key), depth);
        }

        context.Writer.WriteEndObject();

        context.Source = anchor.Source;
        ValueRuleChecker.CheckCounts(context, keys.Count, rules.Counts, SR.UnitEntry, SR.UnitEntries, path, anchor.Place, anchor.Token);
    }

    // Checks the items of a list. The path of each item counts from firstItem, because a populated list adds the items to
    // the ones it already has.
    private void CheckList(
        JsonElement value,
        ListContract list,
        ValueRules rules,
        OptionsPath path,
        SourcePlace place,
        int depth,
        int firstItem)
    {
        var context = Context;
        context.Writer.WriteStartArray();

        int index = 0;

        foreach (var item in value.EnumerateArray())
        {
            var itemPath = path.Append(firstItem + index);
            CheckValue(item, place.Child(index), list.Item, list.ItemIsNullable, rules.ForItems(), itemPath, depth);
            index++;
        }

        context.Writer.WriteEndArray();

        ValueRuleChecker.CheckCounts(context, index, rules.Counts, SR.UnitItem, SR.UnitItems, path, place, PlaceToken.Value);
    }

    private void CheckMemberValue(
        JsonElement value,
        SourcePlace place,
        MemberContract member,
        OptionsPath path,
        int depth,
        int firstItem)
    {
        var context = Context;

        // [Required] refuses null for a member that takes null otherwise.
        if (value.ValueKind == JsonValueKind.Null && member.Required is not null && member.IsNullable)
        {
            context.Report(ValueRuleChecker.MissingRequired(member, path), place, PlaceToken.Value);
            context.Writer.WriteNullValue();
            return;
        }

        if (member.AttributeRules.Count == 0)
        {
            CheckValue(value, place, member.Type, member.IsNullable, ValueRules.Of(member), path, depth, firstItem);
            return;
        }

        AttributeRunner.CheckWithAttributes(
            context,
            member,
            path,
            context.Source,
            place,
            PlaceToken.Value,
            () => CheckValue(value, place, member.Type, member.IsNullable, ValueRules.Of(member), path, depth, firstItem));
    }

    // Merges the values of a section or a dictionary: the keys of each object value and the rests of the colon keys,
    // in source order.
    private void CheckMerged(
        List<Entry> values,
        TypeContract type,
        ValueRules rules,
        OptionsPath path,
        int depth,
        bool isRoot,
        object? start = null)
    {
        var context = Context;
        List<Entry> entries = [];
        Anchor? anchor = null;

        foreach (var value in values)
        {
            context.Source = value.Source;

            if (value.IsColon)
            {
                anchor ??= new(value.Source, value.Place, PlaceToken.Key);

                // The rest of a colon key is a key of the section, like a key of a spelled-out section.
                entries.Add(value with { IsColon = false });
                continue;
            }

            if (context.ExpectKind(value.Value, JsonValueKind.Object, SR.KindObject, path, value.Place)
                && !context.IsTooDeep(depth, path, value.Place, PlaceToken.Value))
            {
                anchor ??= new(value.Source, value.Place, PlaceToken.Container);
                entries.AddRange(EntriesOf(value.Value, path, value.Place, value.Source));
            }
        }

        if (anchor is not { } at)
        {
            // Every value had the wrong kind, and nothing is left to write.
            return;
        }

        if (values.Exists(static value => value.IsColon) && context.IsTooDeep(depth, path, at.Place, at.Token))
        {
            return;
        }

        switch (type)
        {
            case ObjectContract section:
            {
                SectionChecker.CheckSection(this, entries, section, path, at, depth + 1, isRoot, start);
                break;
            }
            case DictionaryContract dictionary:
            {
                CheckDictionary(entries, dictionary, rules, path, at, depth + 1);
                break;
            }
        }
    }

    // Returns the values that make up the result of a place and checks each value that a later value of its own source
    // replaces, because System.Text.Json converts every occurrence of a key. The values of a source before the result
    // aren't checked, because a later source replaces them. A replaced value is checked without the rules about presence
    // when the result merges several sources, because another source can set the member it misses. Returns whether a
    // null of a populated member comes right before the result.
    private List<Entry> CheckReplaced(
        List<Entry> values,
        TypeContract type,
        bool isNullable,
        ValueRules rules,
        MemberContract? member,
        OptionsPath path,
        int depth,
        out bool clears)
    {
        var context = Context;
        bool merges = type is ObjectContract or DictionaryContract;

        // Keeps every value of a populated member, because System.Text.Json fills the same object or list with each
        // occurrence. OptionsReaderSettings resolves the handling of the type into each of its members.
        bool populates = member?.Property.ObjectCreationHandling == JsonObjectCreationHandling.Populate;
        List<Entry> kept = [];
        List<Entry> replaced = [];
        int start = 0;

        for (int i = 0; i < values.Count; i++)
        {
            var value = values[i];

            // A source sets a place either through direct keys or through colon keys, so a direct value is replaced
            // when the next value is from its source.
            if (!populates && !value.IsColon && i + 1 < values.Count && values[i + 1].Source == value.Source)
            {
                replaced.Add(value);
                continue;
            }

            // A populated list adds the items of each later value of the same source, until a null.
            bool adds = populates && start < kept.Count && kept[^1].Source == value.Source && !IsNull(kept[^1]);

            if (IsNull(value) || (!merges && !adds))
            {
                start = kept.Count;
            }

            kept.Add(value);
        }

        // The values after the last null start the result over, unless the null is the last value.
        if (merges && start < kept.Count - 1 && IsNull(kept[start]))
        {
            start++;
        }

        var result = kept.GetRange(start, kept.Count - start);
        clears = populates && start > 0 && IsNull(kept[start - 1]);
        int firstSource = result[0].Source;
        bool checksPresence = context.ChecksPresence;
        context.ChecksPresence &= firstSource == result[^1].Source;

        // Checks the values that a null of a populated member clears too, because System.Text.Json converts them first.
        foreach (var value in replaced.Concat(kept.Take(start)))
        {
            if (value.Source >= firstSource)
            {
                context.CheckDiscarded(() => CheckSingle(value, type, isNullable, rules, member, path, depth));
            }
        }

        context.ChecksPresence = checksPresence;
        return result;
    }

    private void CheckSingle(
        Entry value,
        TypeContract type,
        bool isNullable,
        ValueRules rules,
        MemberContract? member,
        OptionsPath path,
        int depth,
        int firstItem = 0)
    {
        Context.Source = value.Source;

        if (member is not null)
        {
            CheckMemberValue(value.Value, value.Place, member, path, depth, firstItem);
        }
        else
        {
            CheckValue(value.Value, value.Place, type, isNullable, rules, path, depth);
        }
    }

    private void CheckValue(
        JsonElement value,
        SourcePlace place,
        TypeContract type,
        bool isNullable,
        ValueRules rules,
        OptionsPath path,
        int depth,
        int firstItem = 0)
    {
        var context = Context;
        context.NotePlace(path, context.Source, place, PlaceToken.Value);

        if (value.ValueKind == JsonValueKind.Null)
        {
            if (!isNullable)
            {
                context.Report(OptionsError.NullNotAllowed(path.ToString()), place, PlaceToken.Value);
            }

            context.Writer.WriteNullValue();
            return;
        }

        switch (type)
        {
            case ObjectContract or DictionaryContract:
            {
                CheckMerged([new("", "", path, value, place, context.Source)], type, rules, path, depth, isRoot: false);
                break;
            }
            case ListContract list:
            {
                if (context.ExpectKind(value, JsonValueKind.Array, SR.KindArray, path, place)
                    && !context.IsTooDeep(depth, path, place, PlaceToken.Value))
                {
                    CheckList(value, list, rules, path, place, depth + 1, firstItem);
                }

                break;
            }
            case IntegerContract integer:
            {
                ScalarChecker.CheckInteger(context, value, integer, rules, path, place);
                break;
            }
            case FloatContract number:
            {
                ScalarChecker.CheckFloat(context, value, number, rules, path, place);
                break;
            }
            case DecimalContract:
            {
                ScalarChecker.CheckDecimal(context, value, rules, path, place);
                break;
            }
            case BoolContract:
            {
                ScalarChecker.CheckBoolean(context, value, path, place);
                break;
            }
            case StringContract:
            {
                ScalarChecker.CheckString(context, value, rules, path, place);
                break;
            }
            case ChoiceContract choice:
            {
                ScalarChecker.CheckChoice(context, value, choice, path, place, depth);
                break;
            }
            case AnyContract any:
            {
                if (UntypedChecker.ExpectAnyKind(context, value, any.Kind, path, place)
                    && UntypedChecker.CheckAny(context, value, path, place, depth, !context.AllowsDuplicateKeys))
                {
                    value.WriteTo(context.Writer);
                }

                break;
            }
            case LeafContract leaf:
            {
                // A converter reads whatever the value has, so its keys and its depth are checked as untyped first.
                int errorCount = context.Errors.Count;

                if (UntypedChecker.CheckAny(context, value, path, place, depth, !context.AllowsDuplicateKeys) && context.Errors.Count == errorCount)
                {
                    UntypedChecker.CheckLeaf(context, value, leaf, path, place);
                    value.WriteTo(context.Writer);
                }

                break;
            }
        }
    }

    private static List<Entry> EntriesOf(
        JsonElement value,
        OptionsPath path,
        SourcePlace place,
        int source)
    {
        List<Entry> entries = [];
        int ordinal = 0;

        foreach (var property in value.EnumerateObject())
        {
            entries.Add(new(property.Name, property.Name, path.Append(property.Name), property.Value, place.Child(ordinal++), source));
        }

        return entries;
    }

    private static bool IsNull(Entry value)
    {
        return !value.IsColon && value.Value.ValueKind == JsonValueKind.Null;
    }
}

/// <summary>
///     The rules that apply to a value: the item rules of its member, and the count rules on the member's own value.
/// </summary>
internal readonly record struct ValueRules(
    IReadOnlyList<ValueRule> Items,
    IReadOnlyList<CountRule> Counts,
    RequiredRule? Required)
{
    public static ValueRules None { get; } = new([], [], null);

    public static ValueRules Of(MemberContract member)
    {
        return new(member.ItemRules, member.CountRules, member.Required);
    }

    // An item of a list or a dictionary keeps the item rules, while the counts and [Required] only apply to the
    // member's own value.
    public ValueRules ForItems()
    {
        return new(Items, [], null);
    }
}
