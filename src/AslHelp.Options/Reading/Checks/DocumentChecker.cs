using AslHelp.Options.Contracts;
using AslHelp.Options.Errors;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace AslHelp.Options.Reading.Checks;

/// <summary>
///     Checks a document against a contract, collects every error and writes the document that STJ binds.
/// </summary>
/// <remarks>
///     <para>
///         The pass resolves every choice before System.Text.Json reads the document: integers as plain numbers, enums
///         as their underlying numbers, colon keys spelled out as sections and dictionary keys in their canonical form.
///         A dictionary key of a type that System.Text.Json reads itself stays as the source spells it. An error only
///         ends the check of its own value, not the pass.
///     </para>
///     <para>
///         The writer skips its own validation, because what the pass writes only matters when it didn't find any error.
///     </para>
///     <para>
///         The checker creates 1 <see cref="SectionChecker"/> and 1 <see cref="DictionaryChecker"/>, which share its
///         <see cref="CheckContext"/> and send the value of each member and entry back to <see cref="CheckSlot"/>.
///     </para>
/// </remarks>
internal sealed class DocumentChecker
{
    private readonly CheckContext _context;
    private readonly DictionaryChecker _dictionaryChecker;
    private readonly SectionChecker _sectionChecker;

    /// <param name="writer">The writer of the normalized document.</param>
    /// <param name="settings">
    ///     The settings with the depth limit, the handling of repeated keys and the bind options that bind a value for its
    ///     validation attributes.
    /// </param>
    /// <param name="sourceCount">The number of sources of the read.</param>
    /// <param name="textSources">The indexes of the text sources, whose errors describe text instead of JSON.</param>
    /// <param name="places">
    ///     The map to fill with the place of the value at each checked path, or <see langword="null"/> to skip it. The
    ///     pass checks the values of a path in source order, so each path maps to the value that the bind takes. The
    ///     index of an item in a populated list counts the items that the list starts with.
    /// </param>
    public DocumentChecker(
        Utf8JsonWriter writer,
        OptionsReaderSettings settings,
        int sourceCount,
        HashSet<int> textSources,
        Dictionary<string, Anchor>? places)
    {
        _context = new(writer, settings, sourceCount, textSources, places);
        _dictionaryChecker = new(_context, this);
        _sectionChecker = new(_context, this);
    }

    /// <summary>
    ///     The errors the check found, in the order it found them.
    /// </summary>
    public IReadOnlyList<PlacedError> Errors => _context.Errors;

    /// <summary>
    ///     Checks the documents of every source as 1 merged document and writes the normalized form of it.
    /// </summary>
    /// <param name="roots">The root of each source, in source order, or <see langword="null"/> for a source that isn't JSON.</param>
    /// <param name="root">The contract of the root.</param>
    /// <param name="isNullable">Whether the root may be <see langword="null"/>.</param>
    /// <remarks>
    ///     The sources that parsed are checked even when another source didn't parse, which lets the read report their
    ///     problems too. The rules about presence are skipped then, because the broken source may set a member that looks
    ///     missing.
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
                _context.ChecksPresence = false;
            }
        }

        if (values.Count > 0)
        {
            CheckSlot(values, root, isNullable, ValueRules.None, member: null, OptionsPath.Document, depth: 0, isRoot: true);
        }
    }

    /// <summary>
    ///     Checks the values of 1 place from every source and writes the value the bind takes.
    /// </summary>
    /// <remarks>
    ///     A section or a dictionary merges the values after the last null, a populated list adds the values of the last
    ///     source and anything else takes the last value. A later value in the same source replaces an earlier value,
    ///     like a later source does. A populated section is filled into the start object, if there is one.
    /// </remarks>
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
        if (values.Count > 1)
        {
            values = CheckReplaced(values, type, isNullable, rules, member, path, depth, out bool clears);

            // Writes the null before the values after it, because System.Text.Json sets a populated member to null and
            // then fills a new object.
            if (clears)
            {
                start = null;
                _context.Writer.WriteNullValue();
                _context.Writer.WritePropertyName(member!.Key);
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
                _context.Writer.WritePropertyName(member!.Key);

                if (_context.Places is not null && values[i].Value.ValueKind == JsonValueKind.Array)
                {
                    firstItem += values[i].Value.GetArrayLength();
                }
            }

            CheckSingle(last, type, isNullable, rules, member, path, depth, firstItem);
            return;
        }

        Anchor anchor = new(last.Source, last.Place, last.IsColon ? PlaceToken.Key : PlaceToken.Value);
        _context.NotePlace(path, anchor.Source, anchor.Place, anchor.Token);

        if (member is not { AttributeRules.Count: > 0 })
        {
            CheckMerged(values, type, rules, path, depth, isRoot, start);
            return;
        }

        // Validation attributes check the merged value, like [Required] does.
        int errorCount = _context.ErrorCount;
        byte[] normalized;

        using (var buffer = _context.Buffer())
        {
            CheckMerged(values, type, rules, path, depth, isRoot, start);
            normalized = buffer.ToArray();
        }

        WriteValidated(normalized, errorCount, member, path, anchor);
    }

    // Appends the keys of an object value to the entries of a section or a dictionary.
    private static void AddEntries(
        List<Entry> entries,
        JsonElement value,
        OptionsPath path,
        SourcePlace place,
        int source)
    {
        int ordinal = 0;

        foreach (var property in value.EnumerateObject())
        {
            entries.Add(new(property.Name, property.Name, path.Append(property.Name), property.Value, place.Child(ordinal++), source));
        }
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
        _context.Writer.WriteStartArray();

        int index = 0;

        foreach (var item in value.EnumerateArray())
        {
            var itemPath = path.Append(firstItem + index);
            CheckValue(item, place.Child(index), list.Item, list.ItemIsNullable, rules.ForItems(), itemPath, depth);
            index++;
        }

        _context.Writer.WriteEndArray();

        ValueRuleChecker.CheckCounts(_context, index, rules.Counts, SR.UnitItem, SR.UnitItems, path, place, PlaceToken.Value);
    }

    private void CheckMemberValue(
        JsonElement value,
        SourcePlace place,
        MemberContract member,
        OptionsPath path,
        int depth,
        int firstItem)
    {
        // [Required] doesn't allow null for a member that takes null otherwise.
        if (value.ValueKind == JsonValueKind.Null && member.Required is not null && member.IsNullable)
        {
            _context.Report(ValueRuleChecker.MissingRequired(member, path), place, PlaceToken.Value);
            _context.Writer.WriteNullValue();
            return;
        }

        if (member.AttributeRules.Count == 0)
        {
            CheckValue(value, place, member.Type, member.IsNullable, ValueRules.Of(member), path, depth, firstItem);
            return;
        }

        Anchor anchor = new(_context.Source, place, PlaceToken.Value);
        int errorCount = _context.ErrorCount;
        byte[] normalized;

        using (var buffer = _context.Buffer())
        {
            CheckValue(value, place, member.Type, member.IsNullable, ValueRules.Of(member), path, depth, firstItem);
            normalized = buffer.ToArray();
        }

        WriteValidated(normalized, errorCount, member, path, anchor);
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
        List<Entry> entries = [];
        Anchor? anchor = null;

        foreach (var value in values)
        {
            _context.Source = value.Source;

            if (value.IsColon)
            {
                anchor ??= new(value.Source, value.Place, PlaceToken.Key);

                // The rest of a colon key is a key of the section, like a key of a spelled-out section.
                entries.Add(value with { IsColon = false });
                continue;
            }

            if (_context.ExpectKind(value.Value, JsonValueKind.Object, SR.KindObject, path, value.Place)
                && !_context.IsTooDeep(depth, path, value.Place, PlaceToken.Value))
            {
                anchor ??= new(value.Source, value.Place, PlaceToken.Container);
                AddEntries(entries, value.Value, path, value.Place, value.Source);
            }
        }

        if (anchor is not { } at)
        {
            // Stops because every value had the wrong kind and there is nothing to write.
            return;
        }

        if (values.Exists(static value => value.IsColon) && _context.IsTooDeep(depth, path, at.Place, at.Token))
        {
            return;
        }

        switch (type)
        {
            case ObjectContract section:
            {
                _sectionChecker.CheckSection(entries, section, path, at, depth + 1, isRoot, start);
                break;
            }
            case DictionaryContract dictionary:
            {
                _dictionaryChecker.CheckDictionary(entries, dictionary, rules, path, at, depth + 1);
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
        bool checksPresence = _context.ChecksPresence;
        _context.ChecksPresence &= firstSource == result[^1].Source;

        // Checks the values that a null of a populated member clears too, because System.Text.Json converts them first.
        if (replaced.Count > 0 || start > 0)
        {
            using (_context.Discard())
            {
                foreach (var value in replaced)
                {
                    if (value.Source >= firstSource)
                    {
                        CheckSingle(value, type, isNullable, rules, member, path, depth);
                    }
                }

                for (int i = 0; i < start; i++)
                {
                    if (kept[i].Source >= firstSource)
                    {
                        CheckSingle(kept[i], type, isNullable, rules, member, path, depth);
                    }
                }
            }
        }

        _context.ChecksPresence = checksPresence;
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
        _context.Source = value.Source;

        if (member is not null)
        {
            CheckMemberValue(value.Value, value.Place, member, path, depth, firstItem);
        }
        else
        {
            CheckValue(value.Value, value.Place, type, isNullable, rules, path, depth);
        }
    }

    // Checks 1 value of a place against its type and the rules of its member.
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
        _context.NotePlace(path, _context.Source, place, PlaceToken.Value);

        if (value.ValueKind == JsonValueKind.Null)
        {
            if (!isNullable)
            {
                _context.Report(OptionsError.NullNotAllowed(path.ToString()), place, PlaceToken.Value);
            }

            _context.Writer.WriteNullValue();
            return;
        }

        switch (type)
        {
            case ObjectContract or DictionaryContract:
            {
                CheckMerged([new("", "", path, value, place, _context.Source)], type, rules, path, depth, isRoot: false);
                break;
            }
            case ListContract list:
            {
                if (_context.ExpectKind(value, JsonValueKind.Array, SR.KindArray, path, place)
                    && !_context.IsTooDeep(depth, path, place, PlaceToken.Value))
                {
                    CheckList(value, list, rules, path, place, depth + 1, firstItem);
                }

                break;
            }
            case IntegerContract integer:
            {
                ScalarChecker.CheckInteger(_context, value, integer, rules, path, place);
                break;
            }
            case FloatContract number:
            {
                ScalarChecker.CheckFloat(_context, value, number, rules, path, place);
                break;
            }
            case DecimalContract:
            {
                ScalarChecker.CheckDecimal(_context, value, rules, path, place);
                break;
            }
            case BoolContract:
            {
                ScalarChecker.CheckBoolean(_context, value, path, place);
                break;
            }
            case StringContract:
            {
                ScalarChecker.CheckString(_context, value, rules, path, place);
                break;
            }
            case ChoiceContract choice:
            {
                ScalarChecker.CheckChoice(_context, value, choice, path, place, depth);
                break;
            }
            case AnyContract any:
            {
                if (SerializerValueChecker.ExpectAnyKind(_context, value, any.Kind, path, place)
                    && SerializerValueChecker.CheckAny(_context, value, path, place, depth, !_context.AllowsDuplicateKeys))
                {
                    value.WriteTo(_context.Writer);
                }

                break;
            }
            case LeafContract leaf:
            {
                // A converter reads whatever the value has, so its keys and its depth are checked as untyped first.
                int errorCount = _context.ErrorCount;

                if (SerializerValueChecker.CheckAny(_context, value, path, place, depth, !_context.AllowsDuplicateKeys)
                    && _context.ErrorCount == errorCount)
                {
                    SerializerValueChecker.CheckLeaf(_context, value, leaf, path, place);
                    value.WriteTo(_context.Writer);
                }

                break;
            }
        }
    }

    private static bool IsNull(Entry value)
    {
        return !value.IsColon && value.Value.ValueKind == JsonValueKind.Null;
    }

    // Binds the buffered value for the validation attributes of its member when its check didn't find an error, then
    // writes it into the document.
    private void WriteValidated(
        byte[] normalized,
        int errorCount,
        MemberContract member,
        OptionsPath path,
        Anchor anchor)
    {
        if (_context.ErrorCount == errorCount)
        {
            _context.Source = anchor.Source;
            BoundValueChecker.CheckAttributes(_context, normalized, member, path, anchor);
        }

        // Skips an empty output, which a value with errors can leave behind.
        if (normalized.Length > 0)
        {
            _context.Writer.WriteRawValue(normalized, skipInputValidation: true);
        }
    }
}
