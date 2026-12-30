using AslHelp.Options.Contracts;
using AslHelp.Options.Errors;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace AslHelp.Options.Reading.Checks;

/// <summary>
///     Checks a document against a contract, collects every error and writes the document that System.Text.Json binds.
/// </summary>
internal sealed class DocumentChecker
{
    private readonly CheckContext _context;
    private readonly DictionaryChecker _dictionaryChecker;
    private readonly SectionChecker _sectionChecker;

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

    public IReadOnlyList<PlacedError> Errors => _context.Errors;

    /// <summary>
    ///     Checks the documents of every source as 1 merged document and writes its normalized form.
    /// </summary>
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
                // Skips the rules about presence, because a source that isn't JSON may set a member that looks missing.
                _context.ChecksPresence = false;
            }
        }

        if (values.Count > 0)
        {
            CheckSlot(values, root, isNullable, ValueRules.None, member: null, OptionsPath.Document, depth: 0, isRoot: true);
        }
    }

    /// <summary>
    ///     Checks the values of 1 place from every source and writes the value that the bind takes.
    /// </summary>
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

            // Writes the `null` first, because System.Text.Json then fills a new object instead of the populated object.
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
            // Counts the items a populated list starts with, because the places use the index in the bound list.
            int firstItem = type is ListContract && start is IEnumerable items ? items.Cast<object?>().Count() : 0;

            // Writes the key again for each value of a populated list, because System.Text.Json adds the items of all of them.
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

        // Buffers the merged value, because the validation attributes check it before it's written.
        int errorCount = _context.ErrorCount;
        byte[] normalized;

        using (var buffer = _context.Buffer())
        {
            CheckMerged(values, type, rules, path, depth, isRoot, start);
            normalized = buffer.ToArray();
        }

        WriteValidated(normalized, errorCount, member, path, anchor);
    }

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
        // Reports `null` for a nullable member too, because `[Required]` doesn't allow it.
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

                // Adds the rest of a colon key like a key of a spelled-out section or dictionary.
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
            // Doesn't write anything, because no value was an object within the depth limit.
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

    // Also checks a value that its own source replaces, because System.Text.Json converts every occurrence of a key.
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

        // Keeps every value of a populated member, because System.Text.Json fills the same object or list with each of them.
        bool populates = member?.Property.ObjectCreationHandling == JsonObjectCreationHandling.Populate;
        List<Entry> kept = [];
        List<Entry> replaced = [];
        int start = 0;

        for (int i = 0; i < values.Count; i++)
        {
            var value = values[i];

            // Only looks at the next value, because the values of 1 source are either all direct or all from colon keys.
            if (!populates && !value.IsColon && i + 1 < values.Count && values[i + 1].Source == value.Source)
            {
                replaced.Add(value);
                continue;
            }

            // Adds the items of a populated list to the earlier values of the same source, until a `null`.
            bool adds = populates && start < kept.Count && kept[^1].Source == value.Source && !IsNull(kept[^1]);

            if (IsNull(value) || (!merges && !adds))
            {
                start = kept.Count;
            }

            kept.Add(value);
        }

        // Skips a `null` with values after it, because they start the result over.
        if (merges && start < kept.Count - 1 && IsNull(kept[start]))
        {
            start++;
        }

        var result = kept.GetRange(start, kept.Count - start);
        clears = populates && start > 0 && IsNull(kept[start - 1]);
        int firstSource = result[0].Source;
        bool checksPresence = _context.ChecksPresence;
        // Skips the rules about presence for several sources, because another source can set the missing member.
        _context.ChecksPresence &= firstSource == result[^1].Source;

        // Checks the values that a `null` of a populated member clears too, because System.Text.Json converts them first.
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
                // Checks the keys and the depth as untyped first, because a converter can take any value.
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
