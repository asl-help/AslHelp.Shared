using AslHelp.Options.Contracts;
using AslHelp.Options.Errors;
using System;
using System.Collections;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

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
    // The exact value of double.MaxValue.
    private const string DoubleLimit =
        "1797693134862315708145274237317043567980705675258449965989174768031572607800285387605895586327668781715"
        + "4045895351438246423432132688946418276846754670353751698604991057655128207624549009038932894407586850845"
        + "5133942304583236903222948165808559332123348274797826204144723168738177180919299881250404026184124858368";

    private const string DecimalLimit = "79228162514264337593543950335";

    // The midpoint between float.MaxValue and 2^128, the least double that rounds to infinity as a float.
    private const double SingleLimit = 3.4028235677973366E+38;

    private readonly bool _allowsDuplicateKeys;
    private readonly List<PlacedError> _errors = [];
    private readonly OptionsReaderSettings _settings;
    private readonly int _sourceCount;
    private readonly IReadOnlyCollection<int> _textSources;
    private Utf8JsonWriter _writer;
    private Utf8JsonWriter? _discard;
    private Dictionary<string, Anchor>? _places;
    private bool _checksPresence = true;
    private int _source;
    private bool _tooDeepReported;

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
        _writer = writer;
        _settings = settings;
        _allowsDuplicateKeys = settings.Json.AllowDuplicateProperties;
        _sourceCount = sourceCount;
        _textSources = textSources;
    }

    public IReadOnlyList<PlacedError> Errors => _errors;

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
        get => _places;
        init => _places = value;
    }

    private bool IsTextSource => _textSources.Contains(_source);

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
                _checksPresence = false;
            }
        }

        if (values.Count > 0)
        {
            CheckSlot(values, root, isNullable, ValueRules.None, member: null, OptionsPath.Document, depth: 0, isRoot: true);
        }
    }

    // Counts Unicode code points, as JSON Schema counts the length of a string.
    private static int CountCodePoints(string text)
    {
        int count = text.Length;

        for (int i = 0; i + 1 < text.Length; i++)
        {
            if (char.IsSurrogatePair(text[i], text[i + 1]))
            {
                count--;
                i++;
            }
        }

        return count;
    }

    // White space for [Required] is U+0020 and U+0009 to U+000D, as the schema pattern states it.
    private static bool IsBlank(string text)
    {
        return text.All(static c => c is ' ' or (>= '\t' and <= '\r'));
    }

    private void Report(
        OptionsError error,
        SourcePlace place,
        PlaceToken token)
    {
        _errors.Add(new(error, _source, place, token, IsAbsence: false));
    }

    private void Report(
        OptionsError error,
        int source,
        SourcePlace place,
        PlaceToken token)
    {
        _errors.Add(new(error, source, place, token, IsAbsence: false));
    }

    // An error about a member that no source sets belongs to every source, so it only has a position when there's 1.
    private void ReportAbsent(
        OptionsError error,
        Anchor anchor)
    {
        _errors.Add(new(error, anchor.Source, anchor.Place, anchor.Token, IsAbsence: _sourceCount > 1));
    }

    // Checks a value and discards what it writes. Its errors are still reported. Its places aren't, because the bind
    // doesn't take the value.
    private void CheckDiscarded(Action check)
    {
        var writer = _writer;
        var places = _places;
        _writer = _discard ??= new(Stream.Null, new JsonWriterOptions { SkipValidation = true });
        _places = null;

        check();

        _discard.Flush();
        _writer = writer;
        _places = places;
    }

    private void NotePlace(
        OptionsPath path,
        int source,
        SourcePlace place,
        PlaceToken token)
    {
        _places?[path.ToString()] = new(source, place, token);
    }

    // Checks the values of one place from every source. A section or a dictionary merges the values after the last
    // null. A populated list adds the values of the last source. Anything else takes the last value. A later value of
    // the same source replaces an earlier value, as a later source does. A populated section is filled into the start
    // object, when there is one.
    private void CheckSlot(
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
                _writer.WriteNullValue();
                _writer.WritePropertyName(member!.Key);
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
                _writer.WritePropertyName(member!.Key);

                if (_places is not null && values[i].Value.ValueKind == JsonValueKind.Array)
                {
                    firstItem += values[i].Value.GetArrayLength();
                }
            }

            CheckSingle(last, type, isNullable, rules, member, path, depth, firstItem);
            return;
        }

        var token = last.IsColon ? PlaceToken.Key : PlaceToken.Value;
        NotePlace(path, last.Source, last.Place, token);

        if (member is not { AttributeRules.Count: > 0 })
        {
            CheckMerged(values, type, rules, path, depth, isRoot, start);
            return;
        }

        // The other validation attributes check the merged value, like [Required].
        var merged = values;

        CheckWithAttributes(member, path, last.Source, last.Place, token, () => CheckMerged(merged, type, rules, path, depth, isRoot, start));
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
        bool checksPresence = _checksPresence;
        _checksPresence &= firstSource == result[^1].Source;

        // Checks the values that a null of a populated member clears too, because System.Text.Json converts them first.
        foreach (var value in replaced.Concat(kept.Take(start)))
        {
            if (value.Source >= firstSource)
            {
                CheckDiscarded(() => CheckSingle(value, type, isNullable, rules, member, path, depth));
            }
        }

        _checksPresence = checksPresence;
        return result;
    }

    private static bool IsNull(Entry value)
    {
        return !value.IsColon && value.Value.ValueKind == JsonValueKind.Null;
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
        _source = value.Source;

        if (member is not null)
        {
            CheckMemberValue(value.Value, value.Place, member, path, depth, firstItem);
        }
        else
        {
            CheckValue(value.Value, value.Place, type, isNullable, rules, path, depth);
        }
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
            _source = value.Source;

            if (value.IsColon)
            {
                anchor ??= new(value.Source, value.Place, PlaceToken.Key);

                // The rest of a colon key is a key of the section, like a key of a spelled-out section.
                entries.Add(value with { IsColon = false });
                continue;
            }

            if (ExpectKind(value.Value, JsonValueKind.Object, SR.KindObject, path, value.Place)
                && !IsTooDeep(depth, path, value.Place, PlaceToken.Value))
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

        if (values.Exists(static value => value.IsColon) && IsTooDeep(depth, path, at.Place, at.Token))
        {
            return;
        }

        switch (type)
        {
            case ObjectContract section:
            {
                CheckSection(entries, section, path, at, depth + 1, isRoot, start);
                break;
            }
            case DictionaryContract dictionary:
            {
                CheckDictionary(entries, dictionary, rules, path, at, depth + 1);
                break;
            }
        }
    }

    // Reports the first value past the depth limit or past the stack of the thread. The error then lists the depth the
    // pass reached.
    private bool IsTooDeep(
        int depth,
        OptionsPath path,
        SourcePlace place,
        PlaceToken token)
    {
        if (depth < _settings.MaxDepth && ExecutionStack.IsSufficient())
        {
            return false;
        }

        if (!_tooDeepReported)
        {
            _tooDeepReported = true;
            Report(OptionsError.TooDeep(path.ToString(), Math.Min(depth, _settings.MaxDepth)), place, token);
        }

        return true;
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
        NotePlace(path, _source, place, PlaceToken.Value);

        if (value.ValueKind == JsonValueKind.Null)
        {
            if (!isNullable)
            {
                Report(OptionsError.NullNotAllowed(path.ToString()), place, PlaceToken.Value);
            }

            _writer.WriteNullValue();
            return;
        }

        switch (type)
        {
            case ObjectContract or DictionaryContract:
            {
                CheckMerged([new("", "", path, value, place, _source)], type, rules, path, depth, isRoot: false);
                break;
            }
            case ListContract list:
            {
                if (ExpectKind(value, JsonValueKind.Array, SR.KindArray, path, place) && !IsTooDeep(depth, path, place, PlaceToken.Value))
                {
                    CheckList(value, list, rules, path, place, depth + 1, firstItem);
                }

                break;
            }
            case IntegerContract integer:
            {
                CheckInteger(value, integer, rules, path, place);
                break;
            }
            case FloatContract number:
            {
                CheckFloat(value, number, rules, path, place);
                break;
            }
            case DecimalContract:
            {
                CheckDecimal(value, rules, path, place);
                break;
            }
            case BoolContract:
            {
                if (value.ValueKind is JsonValueKind.True or JsonValueKind.False)
                {
                    _writer.WriteBooleanValue(value.ValueKind == JsonValueKind.True);
                }
                else
                {
                    Report(OptionsError.TypeMismatch(path.ToString(), SR.ExpectBoolean, Actual(value)), place, PlaceToken.Value);
                }

                break;
            }
            case StringContract:
            {
                if (ExpectKind(value, JsonValueKind.String, SR.KindString, path, place))
                {
                    string text = value.GetString()!;
                    CheckStringRules(text, rules, path, place);
                    _writer.WriteStringValue(text);
                }

                break;
            }
            case ChoiceContract choice:
            {
                CheckChoice(value, choice, path, place, depth);
                break;
            }
            case AnyContract any:
            {
                if (ExpectAnyKind(value, any.Kind, path, place) && CheckAny(value, path, place, depth, !_allowsDuplicateKeys))
                {
                    value.WriteTo(_writer);
                }

                break;
            }
            case LeafContract leaf:
            {
                // A converter reads whatever the value has, so its keys and its depth are checked as untyped first.
                int errorCount = _errors.Count;

                if (CheckAny(value, path, place, depth, !_allowsDuplicateKeys) && _errors.Count == errorCount)
                {
                    CheckLeaf(value, leaf, path, place);
                    value.WriteTo(_writer);
                }

                break;
            }
        }
    }

    private bool ExpectKind(
        JsonElement value,
        JsonValueKind kind,
        string expected,
        OptionsPath path,
        SourcePlace place)
    {
        if (value.ValueKind == kind)
        {
            return true;
        }

        Report(OptionsError.TypeMismatch(path.ToString(), expected, JsonKinds.Name(value.ValueKind)), place, PlaceToken.Value);
        return false;
    }

    // A number of a text source that isn't a JSON number arrives as a string, and its error is about the text.
    private bool ExpectNumber(
        JsonElement value,
        OptionsPath path,
        SourcePlace place)
    {
        if (value.ValueKind == JsonValueKind.String && IsTextSource)
        {
            Report(OptionsError.InvalidNumber(path.ToString(), value.GetString()!), place, PlaceToken.Value);
            return false;
        }

        return ExpectKind(value, JsonValueKind.Number, SR.KindNumber, path, place);
    }

    // Names the kind of a value that has the wrong kind, or the text itself for a text source.
    private string Actual(JsonElement value)
    {
        return value.ValueKind == JsonValueKind.String && IsTextSource
            ? $"\"{OptionsError.Printable(value.GetString()!)}\""
            : JsonKinds.Name(value.ValueKind);
    }

    // A JsonObject, JsonArray or JsonValue member takes only its own kinds of value.
    private bool ExpectAnyKind(
        JsonElement value,
        AnyKind kind,
        OptionsPath path,
        SourcePlace place)
    {
        string? expected = (kind, value.ValueKind) switch
        {
            (AnyKind.Object, not JsonValueKind.Object) => SR.KindObject,
            (AnyKind.Array, not JsonValueKind.Array) => SR.KindArray,
            (AnyKind.Value, JsonValueKind.Object or JsonValueKind.Array) => SR.ExpectScalar,
            _ => null,
        };

        if (expected is null)
        {
            return true;
        }

        Report(OptionsError.TypeMismatch(path.ToString(), expected, JsonKinds.Name(value.ValueKind)), place, PlaceToken.Value);
        return false;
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

    private void CheckSection(
        List<Entry> entries,
        ObjectContract section,
        OptionsPath path,
        Anchor anchor,
        int depth,
        bool isRoot,
        object? start)
    {
        var grouping = new SectionEntries(section, path, isRoot, _allowsDuplicateKeys);
        grouping.Add(entries);

        // The rules of a bound section only run on a complete section, which a value that another source replaces
        // isn't.
        if (!section.IsValidated || !_checksPresence)
        {
            WriteSection(section, grouping, path, depth);
            CheckObjectRules(section, grouping, path, anchor);
            return;
        }

        int errorCount = _errors.Count;
        byte[] normalized = WriteToBuffer(() => WriteSection(section, grouping, path, depth));
        CheckObjectRules(section, grouping, path, anchor);

        if (_errors.Count == errorCount)
        {
            RunObjectRules(normalized, section, grouping, path, anchor, start);
        }

        _writer.WriteRawValue(normalized, skipInputValidation: true);
    }

    private void WriteSection(
        ObjectContract section,
        SectionEntries grouping,
        OptionsPath path,
        int depth)
    {
        _writer.WriteStartObject();

        foreach (var item in grouping.Items)
        {
            switch (item)
            {
                case MemberGroup group:
                {
                    CheckGroup(group, section, path.Append(group.Member.Key), depth);
                    break;
                }
                case OpenKey open:
                {
                    CheckOpenKey(open, depth);
                    break;
                }
                case KeyError error:
                {
                    Report(error.Error, error.Source, error.Place, error.Token);
                    break;
                }
            }
        }

        _writer.WriteEndObject();
    }

    // Binds the section and runs the attributes on its class and IValidatableObject.Validate. A result that points at
    // a member is reported at the value of that member.
    private void RunObjectRules(
        byte[] normalized,
        ObjectContract section,
        SectionEntries grouping,
        OptionsPath path,
        Anchor anchor,
        object? start)
    {
        object bound = start is null
            ? JsonSerializer.Deserialize(normalized, _settings.BindOptions.GetTypeInfo(section.Type))!
            : Fill(normalized, section, start);

        foreach (var result in section.Validate(bound, OptionsError.Subject(path.ToString())))
        {
            if (section.FindMember(result) is not { } member)
            {
                ReportAbsent(OptionsError.InvalidValue(path.ToString(), result.ErrorMessage), anchor);
            }
            else if (grouping.DirectOf(member) is { } entry)
            {
                Report(OptionsError.InvalidValue(path.Append(member.Key).ToString(), result.ErrorMessage), entry.Source, entry.Place, PlaceToken.Value);
            }
            else
            {
                ReportAbsent(OptionsError.InvalidValue(path.Append(member.Key).ToString(), result.ErrorMessage), anchor);
            }
        }
    }

    // Fills the start object of a populated section, as the bind does. System.Text.Json doesn't have a public method
    // that fills an existing object, so a JsonTypeInfo of its own returns that object from JsonTypeInfo.CreateObject.
    // The resolver creates a new JsonTypeInfo on each call, which the cache of the options doesn't share.
    private object Fill(
        byte[] normalized,
        ObjectContract section,
        object start)
    {
        var typeInfo = _settings.BindOptions.TypeInfoResolver!.GetTypeInfo(section.Type, _settings.BindOptions)!;
        typeInfo.CreateObject = () => start;

        return JsonSerializer.Deserialize(normalized, typeInfo)!;
    }

    // Returns the object that the getter of a populated member returns on a new owner. System.Text.Json fills that
    // object instead of a new object. The root of several types doesn't have a JsonTypeInfo of its own. There the type
    // that declares the member creates the owner.
    private object? StartOf(
        MemberContract member,
        ObjectContract owner)
    {
        var ownerTypeInfo = owner.TypeInfo ?? _settings.BindOptions.GetTypeInfo(member.Property.DeclaringType);

        return ownerTypeInfo.CreateObject?.Invoke() is { } instance ? member.Property.Get?.Invoke(instance) : null;
    }

    // An unknown key of an open object takes any value, which goes into the extension data unless it's dropped. The
    // pass doesn't check a value that a later source replaces. System.Text.Json doesn't read the keys inside a value it drops, so
    // they can repeat.
    private void CheckOpenKey(
        OpenKey open,
        int depth)
    {
        var entry = open.Entry;
        _source = entry.Source;

        if (open.IsReplaced)
        {
            return;
        }

        if (open.IsDropped)
        {
            CheckDiscarded(() => CheckAny(entry.Value, entry.KeyPath, entry.Place, depth, reportsDuplicateKeys: false));
            return;
        }

        _writer.WritePropertyName(entry.Key);

        if (CheckAny(entry.Value, entry.KeyPath, entry.Place, depth, !_allowsDuplicateKeys))
        {
            entry.Value.WriteTo(_writer);
        }
    }

    private void CheckGroup(
        MemberGroup group,
        ObjectContract owner,
        OptionsPath memberPath,
        int depth)
    {
        var member = group.Member;
        var values = group.All;

        // A section is written one way in each source: spelled out, or through colon keys.
        foreach (int source in values.Where(static value => value.IsColon).Select(static value => value.Source).Distinct().ToList())
        {
            if (values.Exists(value => !value.IsColon && value.Source == source))
            {
                var colon = values.First(value => value.IsColon && value.Source == source);
                Report(OptionsError.ColonKeyConflict(memberPath.ToString(), colon.RawKey), source, colon.Place, PlaceToken.Key);
                values = values.FindAll(value => value.Source != source);
            }
        }

        if (values.Count == 0)
        {
            return;
        }

        // Only the rules of a bound section and the places of the items of a list need the start object, because the
        // check of a value doesn't depend on it.
        bool needsStart = member.Type is ObjectContract { IsValidated: true }
            || (_places is not null && member is { StartsWithItems: true, Type: ListContract });
        object? start = needsStart && member.Property.ObjectCreationHandling == JsonObjectCreationHandling.Populate
            ? StartOf(member, owner)
            : null;

        _writer.WritePropertyName(member.Key);
        CheckSlot(values, member.Type, member.IsNullable, ValueRules.Of(member), member, memberPath, depth, start: start);
    }

    private void CheckMemberValue(
        JsonElement value,
        SourcePlace place,
        MemberContract member,
        OptionsPath path,
        int depth,
        int firstItem)
    {
        // [Required] refuses null for a member that takes null otherwise.
        if (value.ValueKind == JsonValueKind.Null && member.Required is not null && member.IsNullable)
        {
            Report(MissingRequired(member, path), place, PlaceToken.Value);
            _writer.WriteNullValue();
            return;
        }

        if (member.AttributeRules.Count == 0)
        {
            CheckValue(value, place, member.Type, member.IsNullable, ValueRules.Of(member), path, depth, firstItem);
            return;
        }

        CheckWithAttributes(
            member,
            path,
            _source,
            place,
            PlaceToken.Value,
            () => CheckValue(value, place, member.Type, member.IsNullable, ValueRules.Of(member), path, depth, firstItem));
    }

    // The other validation attributes run on the bound value, also on null, so the member's value is checked and
    // written on its own first, then bound by STJ and handed to each attribute, when the check didn't find an error.
    private void CheckWithAttributes(
        MemberContract member,
        OptionsPath path,
        int source,
        SourcePlace place,
        PlaceToken token,
        Action check)
    {
        int errorCount = _errors.Count;
        byte[] normalized = WriteToBuffer(check);

        if (_errors.Count == errorCount)
        {
            _source = source;
            RunAttributes(normalized, member, path, place, token);
        }

        // A value with errors may have written nothing, and the output doesn't matter then.
        if (normalized.Length > 0)
        {
            _writer.WriteRawValue(normalized, skipInputValidation: true);
        }
    }

    // Runs the write into a buffer instead of the document and returns what it wrote.
    private byte[] WriteToBuffer(Action write)
    {
        using MemoryStream buffer = new();
        var writer = _writer;

        using (Utf8JsonWriter bufferWriter = new(buffer, new JsonWriterOptions { SkipValidation = true }))
        {
            _writer = bufferWriter;
            write();
            _writer = writer;
        }

        return buffer.ToArray();
    }

    private void RunAttributes(
        byte[] normalized,
        MemberContract member,
        OptionsPath path,
        SourcePlace place,
        PlaceToken token)
    {
        var typeInfo = member.Type is LeafContract { HasAuthorConverter: true } leaf
            ? leaf.ValueTypeInfo
            : _settings.BindOptions.GetTypeInfo(member.Property.PropertyType);

        object? bound = JsonSerializer.Deserialize(normalized, typeInfo);
        ValidationContext context = new(bound ?? new object()) { DisplayName = OptionsError.Subject(path.ToString()), MemberName = member.Key };

        foreach (var rule in member.AttributeRules)
        {
            if (rule.Attribute.GetValidationResult(bound, context) is { } result && result != ValidationResult.Success)
            {
                Report(OptionsError.InvalidValue(path.ToString(), result.ErrorMessage), place, token);
            }
        }
    }

    private void CheckObjectRules(
        ObjectContract section,
        SectionEntries grouping,
        OptionsPath path,
        Anchor anchor)
    {
        if (!_checksPresence)
        {
            return;
        }

        foreach (var member in section.Members)
        {
            if ((member.IsRequired || member.Required is not null) && !grouping.IsPresent(member))
            {
                ReportAbsent(MissingRequired(member, path.Append(member.Key)), anchor);
            }
        }

        foreach (var member in section.Members)
        {
            if (member.RequiredWhen is { } rule
                && !grouping.IsSet(member)
                && grouping.IsPresent(member) is var present
                && IsRequiredBy(rule, grouping))
            {
                var error = OptionsError.MissingRequiredWhen(
                    path.Append(member.Key).ToString(),
                    path.Append(rule.Decider.Key).ToString(),
                    rule.ValueTexts);
                var direct = grouping.DirectOf(member);

                if (present && direct is { } entry)
                {
                    Report(error, entry.Source, entry.Place, PlaceToken.Value);
                }
                else
                {
                    ReportAbsent(error, anchor);
                }
            }
        }

        foreach (var anyOf in section.AnyOfGroups)
        {
            if (!anyOf.Any(grouping.IsSet))
            {
                ReportAbsent(OptionsError.MissingAnyOf(path.ToString(), string.Join(", ", anyOf.Select(static member => member.Key))), anchor);
            }
        }
    }

    // [Required] with a message of the author's uses it for a missing or null value too, as for an empty string.
    private static OptionsError MissingRequired(
        MemberContract member,
        OptionsPath path)
    {
        return member.Required is { HasAuthorMessage: true } required
            ? AuthorError(OptionsErrorKind.MissingRequired, path.ToString(), required)
            : OptionsError.MissingRequired(path.ToString());
    }

    // Creates the error of a rule whose attribute has a message of the author's, formatted with the quoted path.
    private static OptionsError AuthorError(
        OptionsErrorKind kind,
        string path,
        ValueRule rule)
    {
        return OptionsError.FromAuthor(kind, path, rule.FormatAuthorMessage(OptionsError.Subject(path)));
    }

    private static bool IsRequiredBy(
        RequiredWhenRule rule,
        SectionEntries grouping)
    {
        if (grouping.DirectOf(rule.Decider) is not { } decider)
        {
            return rule.DefaultMatches;
        }

        object? value = (rule.Decider.Type, decider.Value.ValueKind) switch
        {
            (ChoiceContract choice, _) when choice.Names.TryRead(decider.Value, out ulong bits) => bits,
            (BoolContract, JsonValueKind.True) => true,
            (BoolContract, JsonValueKind.False) => false,
            (StringContract, JsonValueKind.String) => decider.Value.GetString(),
            _ => null,
        };

        return value is not null && rule.Values.Contains(value);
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
        _writer.WriteStartArray();

        int index = 0;

        foreach (var item in value.EnumerateArray())
        {
            var itemPath = path.Append(firstItem + index);
            CheckValue(item, place.Child(index), list.Item, list.ItemIsNullable, rules.ForItems(), itemPath, depth);
            index++;
        }

        _writer.WriteEndArray();

        CheckCounts(index, rules.Counts, SR.UnitItem, SR.UnitItems, path, place, PlaceToken.Value);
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
        Dictionary<object, List<Entry>> slots = [];
        List<object> keys = [];

        foreach (var entry in entries)
        {
            _source = entry.Source;
            var entryPath = path.Append(entry.Key);

            if (NormalizeKey(entry, dictionary.Key, path, entryPath) is not { } key)
            {
                continue;
            }

            if (!slots.TryGetValue(key, out var slot))
            {
                slots.Add(key, slot = []);
                keys.Add(key);
            }
            else if (!_allowsDuplicateKeys && slot[^1].Source == entry.Source)
            {
                Report(OptionsError.DuplicateKey(entryPath.ToString()), entry.Place, PlaceToken.Key);
                continue;
            }

            // The rest of a colon key is one dictionary key, so its value is the entry's whole value.
            slot.Add(entry with { IsColon = false, ColonEntered = null });
        }

        _writer.WriteStartObject();

        foreach (object key in keys)
        {
            var slot = slots[key];

            // Writes a key of another type as the source spells it, because System.Text.Json reads that text back as
            // the same key.
            _writer.WritePropertyName(dictionary.Key is SerializerKeyContract ? slot[0].Key : (string)key);
            CheckSlot(slot, dictionary.Value, dictionary.ValueIsNullable, rules.ForItems(), member: null, path.Append(slot[0].Key), depth);
        }

        _writer.WriteEndObject();

        _source = anchor.Source;
        CheckCounts(keys.Count, rules.Counts, SR.UnitEntry, SR.UnitEntries, path, anchor.Place, anchor.Token);
    }

    // Returns the key as the dictionary compares it: an integer as decimal text, an enum as the text of its underlying
    // number and a key of another type as the value System.Text.Json reads from it.
    private object? NormalizeKey(
        Entry entry,
        TypeContract keyType,
        OptionsPath dictionaryPath,
        OptionsPath entryPath)
    {
        switch (keyType)
        {
            case IntegerContract integer:
            {
                bool isHex = entry.Key.StartsWith("0x", StringComparison.OrdinalIgnoreCase)
                    || entry.Key.StartsWith("-0x", StringComparison.OrdinalIgnoreCase);
                var status = isHex
                    ? WholeNumber.TryReadHex(entry.Key.AsSpan(), out var number)
                    : ReadDecimalKey(entry.Key, integer.IsSigned, out number);

                if (status is WholeNumberStatus.Invalid or WholeNumberStatus.NotWhole || (number.IsNegative && !integer.IsSigned && isHex))
                {
                    Report(OptionsError.InvalidKey(entryPath.ToString(), dictionaryPath.ToString(), entry.Key), entry.Place, PlaceToken.Key);
                    return null;
                }

                if (status == WholeNumberStatus.OutOfRange || !number.IsBetween(integer.Minimum, integer.Maximum))
                {
                    Report(OptionsError.OutOfRange(entryPath.ToString(), IntegerBounds(integer), entry.Key), entry.Place, PlaceToken.Key);
                    return null;
                }

                return number.ToString();
            }
            case ChoiceContract choice:
            {
                if (choice.Names.TryParse(entry.Key, out ulong bits))
                {
                    return choice.Names.IsSigned
                        ? unchecked((long)bits).ToString(CultureInfo.InvariantCulture)
                        : bits.ToString(CultureInfo.InvariantCulture);
                }

                Report(OptionsError.UnknownChoice(entryPath.ToString(), choice.Names.DisplayList, entry.Key), entry.Place, PlaceToken.Key);
                return null;
            }
            case SerializerKeyContract serializerKey:
            {
                if (serializerKey.Read(entry.Key) is { } key)
                {
                    return key;
                }

                string keyTypeName = TypeNames.Display(serializerKey.Type);
                var error = OptionsError.InvalidKeyOfType(entryPath.ToString(), dictionaryPath.ToString(), entry.Key, keyTypeName);
                Report(error, entry.Place, PlaceToken.Key);
                return null;
            }
            default:
            {
                return entry.Key;
            }
        }
    }

    // A decimal key is digits, also with leading zeros, as System.Text.Json reads an integer key. A key of a signed type
    // can start with a plus or a minus, which System.Text.Json refuses for an unsigned type. The digits go to
    // TryReadNumber without the zeros, because a JSON number can't start with them.
    private static WholeNumberStatus ReadDecimalKey(
        string key,
        bool isSigned,
        out WholeNumber number)
    {
        number = default;
        bool isNegative = isSigned && key.StartsWith('-', StringComparison.Ordinal);
        var digits = isNegative || (isSigned && key.StartsWith('+', StringComparison.Ordinal)) ? key[1..] : key;

        if (digits.Length == 0 || !digits.All(static c => c is >= '0' and <= '9'))
        {
            return WholeNumberStatus.Invalid;
        }

        string significant = digits.TrimStart('0') is { Length: > 0 } trimmed ? trimmed : "0";

        return WholeNumber.TryReadNumber((isNegative ? "-" + significant : significant).AsSpan(), out number);
    }

    private void CheckInteger(
        JsonElement value,
        IntegerContract integer,
        ValueRules rules,
        OptionsPath path,
        SourcePlace place)
    {
        WholeNumber number;
        string text;

        switch (value.ValueKind)
        {
            case JsonValueKind.Number:
            {
                text = value.GetRawText();
                var status = WholeNumber.TryReadNumber(text.AsSpan(), out number);

                if (status == WholeNumberStatus.NotWhole)
                {
                    Report(OptionsError.NotWhole(path.ToString(), text), place, PlaceToken.Value);
                    return;
                }

                if (status == WholeNumberStatus.OutOfRange)
                {
                    Report(OptionsError.OutOfRange(path.ToString(), IntegerBounds(integer), text), place, PlaceToken.Value);
                    return;
                }

                break;
            }
            case JsonValueKind.String:
            {
                text = value.GetString()!;
                var status = WholeNumber.TryReadHex(text.AsSpan(), out number);

                if (status == WholeNumberStatus.Invalid || (number.IsNegative && !integer.IsSigned))
                {
                    // A text source writes every text that isn't a JSON number as a string, so it can be either form.
                    var error = IsTextSource ? OptionsError.InvalidWholeText(path.ToString(), text) : OptionsError.InvalidHex(path.ToString(), text);
                    Report(error, place, PlaceToken.Value);
                    return;
                }

                if (status == WholeNumberStatus.OutOfRange)
                {
                    Report(OptionsError.OutOfRange(path.ToString(), IntegerBounds(integer), text), place, PlaceToken.Value);
                    return;
                }

                break;
            }
            default:
            {
                Report(OptionsError.TypeMismatch(path.ToString(), SR.ExpectWholeNumber, JsonKinds.Name(value.ValueKind)), place, PlaceToken.Value);
                return;
            }
        }

        if (!number.IsBetween(integer.Minimum, integer.Maximum))
        {
            Report(OptionsError.OutOfRange(path.ToString(), IntegerBounds(integer), text), place, PlaceToken.Value);
            return;
        }

        CheckRange(rules, number.ToString(), text, path, place);

        if (integer.IsSigned)
        {
            _writer.WriteNumberValue(number.ToInt64());
        }
        else
        {
            _writer.WriteNumberValue(number.Magnitude);
        }
    }

    private static string IntegerBounds(IntegerContract integer)
    {
        return SR.FormatBoundsBetween(integer.Minimum.ToString(CultureInfo.InvariantCulture), integer.Maximum.ToString(CultureInfo.InvariantCulture));
    }

    private void CheckFloat(
        JsonElement value,
        FloatContract number,
        ValueRules rules,
        OptionsPath path,
        SourcePlace place)
    {
        if (!ExpectNumber(value, path, place))
        {
            return;
        }

        string text = value.GetRawText();

        if (!ExactNumber.ExponentFitsDouble(text))
        {
            Report(OptionsError.ExponentOutOfRange(path.ToString(), text), place, PlaceToken.Value);
            return;
        }

        // A double takes up to double.MaxValue exactly, so the schema can state the same limit. A float takes every
        // number that rounds to a finite float. System.Text.Json on .NET Framework reads a float as a double first,
        // and a double at the midpoint between float.MaxValue and 2^128 rounds to infinity, so the limit is that
        // double on every framework.
        bool fits = number.IsSingle
            ? double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double parsed) && Math.Abs(parsed) < SingleLimit
            : ExactNumber.CompareMagnitude(text, DoubleLimit) <= 0;

        if (!fits)
        {
            Report(OptionsError.OutOfRange(path.ToString(), number.IsSingle ? SR.BoundsSingle : SR.BoundsDouble, text), place, PlaceToken.Value);
            return;
        }

        CheckRange(rules, text, text, path, place);
        _writer.WriteRawValue(text, skipInputValidation: true);
    }

    private void CheckDecimal(
        JsonElement value,
        ValueRules rules,
        OptionsPath path,
        SourcePlace place)
    {
        if (!ExpectNumber(value, path, place))
        {
            return;
        }

        string text = value.GetRawText();

        if (!ExactNumber.ExponentFitsDecimal(text))
        {
            Report(OptionsError.ExponentOutOfRange(path.ToString(), text), place, PlaceToken.Value);
            return;
        }

        // Digits past the precision of decimal round, but a value past decimal.MaxValue doesn't fit, even when it
        // would round down to it.
        if (ExactNumber.CompareMagnitude(text, DecimalLimit) > 0 || !decimal.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out _))
        {
            Report(OptionsError.OutOfRange(path.ToString(), SR.BoundsDecimal, text), place, PlaceToken.Value);
            return;
        }

        CheckRange(rules, text, text, path, place);
        _writer.WriteRawValue(text, skipInputValidation: true);
    }

    // Compares the number against each [Range], exactly, as a JSON Schema validator compares it against the schema's
    // bounds. The number is decimal text, and the message shows the text the source has, such as a hex string.
    private void CheckRange(
        ValueRules rules,
        string number,
        string text,
        OptionsPath path,
        SourcePlace place)
    {
        foreach (var rule in rules.Items.OfType<RangeRule>())
        {
            if (rule.Admits(number))
            {
                continue;
            }

            var error = rule.HasAuthorMessage
                ? AuthorError(OptionsErrorKind.OutOfRange, path.ToString(), rule)
                : OptionsError.OutOfRange(path.ToString(), RangeBounds(rule), text);

            Report(error, place, PlaceToken.Value);
        }
    }

    // An infinite bound leaves its side open, so the text names only the other side.
    private static string RangeBounds(RangeRule rule)
    {
        if (!rule.MinimumIsExclusive && !rule.MaximumIsExclusive && !rule.Minimum.IsInfinite && !rule.Maximum.IsInfinite)
        {
            return SR.FormatBoundsBetween(rule.Minimum.Text, rule.Maximum.Text);
        }

        string? lower = rule.Minimum.IsInfinite ? null
            : rule.MinimumIsExclusive ? SR.FormatBoundAbove(rule.Minimum.Text)
            : SR.FormatBoundAtLeast(rule.Minimum.Text);
        string? upper = rule.Maximum.IsInfinite ? null
            : rule.MaximumIsExclusive ? SR.FormatBoundBelow(rule.Maximum.Text)
            : SR.FormatBoundAtMost(rule.Maximum.Text);

        return lower is not null && upper is not null ? SR.FormatBoundsBoth(lower, upper) : lower ?? upper!;
    }

    private void CheckStringRules(
        string text,
        ValueRules rules,
        OptionsPath path,
        SourcePlace place)
    {
        if (rules.Required is { AllowEmptyStrings: false } required && IsBlank(text))
        {
            Report(required.HasAuthorMessage
                ? AuthorError(OptionsErrorKind.MissingRequired, path.ToString(), required)
                : OptionsError.Empty(path.ToString()), place, PlaceToken.Value);
        }

        foreach (var rule in rules.Items)
        {
            if (rule is LengthRule length && CountCodePoints(text) is var count && (count < length.Minimum || count > length.Maximum))
            {
                var error = length.HasAuthorMessage
                    ? AuthorError(OptionsErrorKind.InvalidLength, path.ToString(), length)
                    : OptionsError.InvalidLength(
                        path.ToString(),
                        CountText(length.Minimum, length.Maximum, SR.UnitCharacter, SR.UnitCharacters),
                        count);

                Report(error, place, PlaceToken.Value);
            }
            else if (rule is PatternRule pattern)
            {
                CheckPattern(text, pattern, path, place);
            }
        }

        CheckCounts(CountCodePoints(text), rules.Counts, SR.UnitCharacter, SR.UnitCharacters, path, place, PlaceToken.Value);
    }

    private void CheckPattern(
        string text,
        PatternRule pattern,
        OptionsPath path,
        SourcePlace place)
    {
        try
        {
            if (pattern.Regex.IsMatch(text))
            {
                return;
            }

            Report(pattern.HasAuthorMessage
                ? AuthorError(OptionsErrorKind.PatternMismatch, path.ToString(), pattern)
                : OptionsError.PatternMismatch(path.ToString(), pattern.Pattern), place, PlaceToken.Value);
        }
        catch (RegexMatchTimeoutException)
        {
            Report(OptionsError.PatternTimeout(path.ToString(), pattern.Pattern), place, PlaceToken.Value);
        }
    }

    private void CheckCounts(
        int count,
        IReadOnlyList<CountRule> rules,
        string unit,
        string units,
        OptionsPath path,
        SourcePlace place,
        PlaceToken token)
    {
        foreach (var rule in rules)
        {
            if (count < rule.Minimum || count > rule.Maximum)
            {
                Report(rule.HasAuthorMessage
                    ? AuthorError(OptionsErrorKind.InvalidLength, path.ToString(), rule)
                    : OptionsError.InvalidLength(path.ToString(), CountText(rule.Minimum, rule.Maximum, unit, units), count), place, token);
            }
        }
    }

    private static string CountText(
        int minimum,
        int maximum,
        string unit,
        string units)
    {
        string unitFor(int count)
        {
            return count == 1 ? unit : units;
        }

        return (minimum, maximum) switch
        {
            (0, _) => SR.FormatCountAtMost(maximum, unitFor(maximum)),
            (_, int.MaxValue) => SR.FormatCountAtLeast(minimum, unitFor(minimum)),
            _ => SR.FormatCountBetween(minimum, maximum, units),
        };
    }

    private void CheckChoice(
        JsonElement value,
        ChoiceContract choice,
        OptionsPath path,
        SourcePlace place,
        int depth)
    {
        var names = choice.Names;

        if (!names.IsFlags || value.ValueKind != JsonValueKind.Array)
        {
            if (TryReadChoice(value, names, takesList: names.IsFlags, path, place, out ulong bits))
            {
                names.WriteNumber(_writer, bits);
            }

            return;
        }

        if (IsTooDeep(depth, path, place, PlaceToken.Value))
        {
            return;
        }

        ulong combined = 0;
        int index = 0;

        foreach (var item in value.EnumerateArray())
        {
            var itemPlace = place.Child(index);

            if (TryReadChoice(item, names, takesList: false, path.Append(index), itemPlace, out ulong bits))
            {
                combined |= bits;
            }

            index++;
        }

        names.WriteNumber(_writer, combined);
    }

    // Reads 1 string or number of an enum, or reports why it doesn't read. The message for a value of another kind also
    // offers a list when takesList is on, because a flags value can be a list.
    private bool TryReadChoice(
        JsonElement value,
        ChoiceNames names,
        bool takesList,
        OptionsPath path,
        SourcePlace place,
        out ulong bits)
    {
        if (names.TryRead(value, out bits))
        {
            return true;
        }

        string text = value.ValueKind == JsonValueKind.String ? value.GetString()! : value.GetRawText();
        var error = value.ValueKind switch
        {
            JsonValueKind.String => OptionsError.UnknownChoice(path.ToString(), names.DisplayList, text),
            JsonValueKind.Number when names.AllowsNumbers && WholeNumber.TryReadNumber(text.AsSpan(), out _) == WholeNumberStatus.NotWhole
                => OptionsError.NotWhole(path.ToString(), text),
            JsonValueKind.Number when names.AllowsNumbers => OptionsError.OutOfRange(path.ToString(), ChoiceBounds(names), text),
            _ => OptionsError.TypeMismatch(
                path.ToString(),
                takesList ? SR.ExpectFlags : SR.FormatExpectChoice(names.DisplayList),
                JsonKinds.Name(value.ValueKind)),
        };

        Report(error, place, PlaceToken.Value);
        return false;
    }

    private static string ChoiceBounds(ChoiceNames names)
    {
        return SR.FormatBoundsBetween(names.Minimum.ToString(CultureInfo.InvariantCulture), names.Maximum.ToString(CultureInfo.InvariantCulture));
    }

    // An untyped value takes anything, so only its depth is checked. Its keys are checked too when the settings refuse
    // repeated keys. It keeps a repeated key as written, as System.Text.Json keeps it. Returns whether the value stays
    // within the depth limit, since only then can it be written again.
    private bool CheckAny(
        JsonElement value,
        OptionsPath path,
        SourcePlace place,
        int depth,
        bool reportsDuplicateKeys)
    {
        if (value.ValueKind is not (JsonValueKind.Object or JsonValueKind.Array))
        {
            return true;
        }

        if (IsTooDeep(depth, path, place, PlaceToken.Value))
        {
            return false;
        }

        bool fits = true;
        int ordinal = 0;

        if (value.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in value.EnumerateArray())
            {
                fits &= CheckAny(item, path.Append(ordinal), place.Child(ordinal++), depth + 1, reportsDuplicateKeys);
            }

            return fits;
        }

        HashSet<string>? seen = reportsDuplicateKeys ? new(StringComparer.Ordinal) : null;

        foreach (var property in value.EnumerateObject())
        {
            var childPath = path.Append(property.Name);
            var childPlace = place.Child(ordinal++);

            if (seen?.Add(property.Name) == false)
            {
                Report(OptionsError.DuplicateKey(childPath.ToString()), childPlace, PlaceToken.Key);
            }

            fits &= CheckAny(property.Value, childPath, childPlace, depth + 1, reportsDuplicateKeys);
        }

        return fits;
    }

    private void CheckLeaf(
        JsonElement value,
        LeafContract leaf,
        OptionsPath path,
        SourcePlace place)
    {
        // The pattern of the form comes first, so the reader takes the strings the schema takes on every framework.
        if (leaf.Form is { Regex: { } regex } && value.ValueKind == JsonValueKind.String && !regex.IsMatch(value.GetString()!))
        {
            Report(OptionsError.InvalidLeaf(path.ToString(), leaf.Form.Expected), place, PlaceToken.Value);
            return;
        }

        try
        {
            _ = JsonSerializer.Deserialize(value, leaf.ValueTypeInfo);
        }
        catch (JsonException exception)
        {
            var error = leaf.Form is { } form
                ? OptionsError.InvalidLeaf(path.ToString(), form.Expected)
                : OptionsError.InvalidValue(path.ToString(), StjMessages.IsStjText(exception.Message) ? null : exception.Message);

            Report(error, place, PlaceToken.Value);
        }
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

/// <summary>
///     Reads the texts System.Text.Json writes for a <see cref="JsonException"/>.
/// </summary>
/// <remarks>
///     System.Text.Json ends its own texts with the position, such as
///     <c> Path: $.a | LineNumber: 0 | BytePositionInLine: 9.</c>, which a message of a converter's author doesn't have.
/// </remarks>
internal static class StjMessages
{
    private const string LineNumberPart = " LineNumber: ";
    private const string BytePositionPart = " | BytePositionInLine: ";
    private const string PathPart = " Path: ";

    public static bool IsStjText(string message)
    {
        int lineNumber = message.LastIndexOf(LineNumberPart, StringComparison.Ordinal);

        return lineNumber > 0
            && message.EndsWith('.', StringComparison.Ordinal)
            && message.IndexOf(BytePositionPart, lineNumber, StringComparison.Ordinal) > 0
            && message.LastIndexOf(PathPart, lineNumber, StringComparison.Ordinal) >= 0;
    }

    /// <summary>
    ///     Returns the text without the path and position that STJ appends to it.
    /// </summary>
    public static string WithoutPosition(string message)
    {
        int lineNumber = message.LastIndexOf(LineNumberPart, StringComparison.Ordinal);

        if (lineNumber < 0 || message.IndexOf(BytePositionPart, lineNumber, StringComparison.Ordinal) < 0)
        {
            return message;
        }

        string text = message[..lineNumber].TrimEnd(' ', '|');
        int path = text.LastIndexOf(PathPart, StringComparison.Ordinal);

        return (path >= 0 ? text[..path] : text).TrimEnd(' ', '|');
    }
}
/// <summary>
///     Names the JSON kinds in messages, such as <c>an array</c>.
/// </summary>
internal static class JsonKinds
{
    public static string Name(JsonValueKind kind)
    {
        return kind switch
        {
            JsonValueKind.Object => SR.KindObject,
            JsonValueKind.Array => SR.KindArray,
            JsonValueKind.String => SR.KindString,
            JsonValueKind.Number => SR.KindNumber,
            JsonValueKind.True or JsonValueKind.False => SR.KindBoolean,
            _ => SR.KindNull,
        };
    }
}
