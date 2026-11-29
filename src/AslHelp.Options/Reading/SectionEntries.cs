using AslHelp.Options.Contracts;
using AslHelp.Options.Errors;
using System;
using System.Collections.Generic;
using System.Text.Json;

namespace AslHelp.Options.Reading;

/// <summary>
///     One thing the pass checks in an object, in the order of the keys: a member, an unknown key or a key error.
/// </summary>
internal abstract class SectionItem;

/// <summary>
///     The keys of one object that reach one member, from every source: the key itself, or the colon keys that reach into it.
/// </summary>
internal sealed class MemberGroup(MemberContract member) : SectionItem
{
    private readonly HashSet<int> _directSources = [];

    /// <summary>
    ///     The entries in source order: a direct key with its value, or a colon key with the rest after the member's name.
    /// </summary>
    public List<Entry> All { get; } = [];

    public MemberContract Member { get; } = member;

    /// <summary>
    ///     Adds a direct key, or returns <see langword="false"/> when its source has one already.
    /// </summary>
    public bool TryAddDirect(Entry entry)
    {
        if (!_directSources.Add(entry.Source))
        {
            return false;
        }

        All.Add(entry);
        return true;
    }

    /// <summary>
    ///     Returns the value a later source didn't replace, or <see langword="null"/> when only colon keys set the member.
    /// </summary>
    public Entry? LastDirect()
    {
        for (int i = All.Count - 1; i >= 0; i--)
        {
            if (!All[i].IsColon)
            {
                return All[i];
            }
        }

        return null;
    }
}

/// <summary>
///     An unknown key of an open object, whose value is checked as untyped and kept in the extension data or dropped.
/// </summary>
internal sealed class OpenKey(Entry entry, bool isDropped) : SectionItem
{
    public Entry Entry { get; } = entry;

    /// <summary>
    ///     Whether the value goes nowhere: the type drops unknown keys, or a later source sets the key again.
    /// </summary>
    public bool IsDropped { get; set; } = isDropped;
}

/// <summary>
///     An error about a key, reported where the key is.
/// </summary>
internal sealed class KeyError(
    OptionsError error,
    int source,
    SourcePlace place,
    PlaceToken token) : SectionItem
{
    public OptionsError Error { get; } = error;

    public SourcePlace Place { get; } = place;

    public int Source { get; } = source;

    public PlaceToken Token { get; } = token;
}

/// <summary>
///     Groups the keys of one object by the member they reach, and finds the keys that reach none.
/// </summary>
/// <remarks>
///     The grouping is how colon keys expand: <c>"output:kind"</c> joins the group of <c>output</c> with the rest
///     <c>kind</c>. Since the groups don't depend on the order of the keys, neither does the result. Keys of several
///     sources join the same groups, and a key is only a duplicate inside its own source. The items come in the order
///     of the keys, a group at its first key, so the errors of an object come in document order.
/// </remarks>
internal sealed class SectionEntries(
    ObjectContract section,
    OptionsPath path,
    bool isRoot)
{
    private const char ColonSeparator = ':';
    private const string SchemaKey = "$schema";

    private readonly Dictionary<MemberContract, MemberGroup> _groups = [];
    private readonly List<SectionItem> _items = [];
    private readonly Dictionary<string, OpenKey> _openKeys = [with(StringComparer.Ordinal)];
    private readonly HashSet<int> _schemaKeySources = [];

    /// <summary>
    ///     The members, unknown keys of an open object and key errors, in the order of their first key.
    /// </summary>
    public IReadOnlyList<SectionItem> Items => _items;

    public void Add(IEnumerable<Entry> entries)
    {
        foreach (var entry in entries)
        {
            Add(entry);
        }
    }

    /// <summary>
    ///     Returns the value of the member that a later source didn't replace.
    /// </summary>
    public Entry? DirectOf(MemberContract member)
    {
        return Find(member)?.LastDirect();
    }

    public bool IsPresent(MemberContract member)
    {
        return Find(member) is not null;
    }

    /// <summary>
    ///     Whether the member is present and its final value isn't <see langword="null"/>.
    /// </summary>
    public bool IsSet(MemberContract member)
    {
        return Find(member) is { } group && group.All[^1] is var last && (last.IsColon || last.Value.ValueKind != JsonValueKind.Null);
    }

    private MemberGroup? Find(MemberContract member)
    {
        return _groups.TryGetValue(member, out var group) ? group : null;
    }

    private MemberGroup GroupOf(MemberContract member)
    {
        if (Find(member) is { } group)
        {
            return group;
        }

        MemberGroup added = new(member);
        _groups.Add(member, added);
        _items.Add(added);

        return added;
    }

    private void Fail(
        OptionsError error,
        Entry entry,
        PlaceToken token)
    {
        _items.Add(new KeyError(error, entry.Source, entry.Place, token));
    }

    private void Add(Entry entry)
    {
        if (section.TryGetMember(entry.Key, out var member))
        {
            AddDirect(entry, member);
        }
        else if (isRoot && entry.Key == SchemaKey)
        {
            AddSchemaKey(entry);
        }
        else if (entry.Key.IndexOf(ColonSeparator, StringComparison.Ordinal) is var colon and >= 0)
        {
            AddColonKey(entry, colon);
        }
        else
        {
            AddUnknown(entry, entry.Key);
        }
    }

    private void AddDirect(
        Entry entry,
        MemberContract member)
    {
        if (!GroupOf(member).TryAddDirect(entry))
        {
            Fail(OptionsError.DuplicateKey(path.Append(member.Key).ToString()), entry, PlaceToken.Key);
        }
    }

    // $schema points an editor at the schema, so the document may have it at the root, as a string.
    private void AddSchemaKey(Entry entry)
    {
        var schemaPath = path.Append(SchemaKey).ToString();

        if (!_schemaKeySources.Add(entry.Source))
        {
            Fail(OptionsError.DuplicateKey(schemaPath), entry, PlaceToken.Key);
        }
        else if (entry.Value.ValueKind != JsonValueKind.String)
        {
            Fail(OptionsError.TypeMismatch(schemaPath, SR.KindString, JsonKinds.Name(entry.Value.ValueKind)), entry, PlaceToken.Value);
        }
    }

    // Splits one name off the key. A key whose first name isn't a member is an unknown key, which an open object keeps
    // whole. After a member, the rest has to name something: a member of the section, or one key of the dictionary,
    // which may have colons of its own.
    private void AddColonKey(
        Entry entry,
        int colon)
    {
        string name = entry.Key[..colon];
        string rest = entry.Key[(colon + 1)..];

        if (!section.TryGetMember(name, out var member))
        {
            if (name.Length == 0 && (entry.IsColon || !section.IsOpen))
            {
                Fail(OptionsError.ColonKeyEmptyName(entry.KeyPath.ToString(), entry.RawKey), entry, PlaceToken.Key);
            }
            else
            {
                AddUnknown(entry, name);
            }

            return;
        }

        if (rest.Length == 0)
        {
            Fail(OptionsError.ColonKeyEmptyName(entry.KeyPath.ToString(), entry.RawKey), entry, PlaceToken.Key);
            return;
        }

        switch (member.Type)
        {
            case ObjectContract target when entry.ColonEntered?.Contains(target.Type) is true:
            {
                Fail(OptionsError.ColonKeyReentersType(entry.KeyPath.ToString(), entry.RawKey, name), entry, PlaceToken.Key);
                break;
            }
            case ObjectContract target:
            {
                HashSet<Type> entered = entry.ColonEntered is null ? [target.Type] : [.. entry.ColonEntered, target.Type];
                GroupOf(member).All.Add(entry with { Key = rest, IsColon = true, ColonEntered = entered });
                break;
            }
            case DictionaryContract:
            {
                GroupOf(member).All.Add(entry with { Key = rest, IsColon = true });
                break;
            }
            default:
            {
                Fail(OptionsError.ColonKeyNotSection(entry.KeyPath.ToString(), entry.RawKey, path.Append(name).ToString()), entry, PlaceToken.Key);
                break;
            }
        }
    }

    private void AddUnknown(
        Entry entry,
        string name)
    {
        if (!section.IsOpen)
        {
            // The message shows a long key cut, as it does a long value.
            var keyPath = path.Append(name).ToString();
            var shownPath = path.Append(OptionsError.Shorten(name)).ToString();
            var error = isRoot
                ? OptionsError.UnknownRootKey(keyPath, shownPath, section.KeyList)
                : OptionsError.UnknownKey(keyPath, shownPath, path.ToString(), section.KeyList);

            Fail(error, entry, PlaceToken.Key);
            return;
        }

        // An open object checks its unknown keys like any other: a key twice in one source is a duplicate, and a key a
        // later source sets again replaces the earlier value.
        if (_openKeys.TryGetValue(entry.Key, out var earlier))
        {
            if (earlier.Entry.Source == entry.Source)
            {
                Fail(OptionsError.DuplicateKey(path.Append(entry.Key).ToString()), entry, PlaceToken.Key);
                return;
            }

            earlier.IsDropped = true;
        }

        OpenKey added = new(entry, isDropped: section.DropsUnknownKeys);
        _openKeys[entry.Key] = added;
        _items.Add(added);
    }
}
