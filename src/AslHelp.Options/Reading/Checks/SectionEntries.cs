using AslHelp.Options.Contracts;
using AslHelp.Options.Errors;
using AslHelp.Options.Json;
using System;
using System.Collections.Generic;
using System.Text.Json;

namespace AslHelp.Options.Reading.Checks;

/// <summary>
///     Represents a member, an unknown key or a key error of an object.
/// </summary>
internal abstract class SectionItem;

/// <summary>
///     Represents the keys of 1 object that reach 1 member, directly or as colon keys.
/// </summary>
internal sealed class MemberGroup(MemberContract member) : SectionItem
{
    private int _lastDirectSource = -1;

    /// <summary>
    ///     Gets the direct keys and the colon keys in source order.
    /// </summary>
    public List<Entry> All { get; } = [];

    public MemberContract Member { get; } = member;

    public void AddDirect(Entry entry)
    {
        _lastDirectSource = entry.Source;
        All.Add(entry);
    }

    public bool HasDirectKeyFrom(int source)
    {
        // Only compares with the last source, because the entries arrive in source order.
        return _lastDirectSource == source;
    }

    /// <summary>
    ///     Returns the last direct value, or <see langword="null"/> when only colon keys set the member.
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
///     Represents an unknown key of an object that takes unknown keys.
/// </summary>
internal sealed class OpenKey(Entry entry, bool isDropped) : SectionItem
{
    /// <summary>
    ///     Gets the earlier occurrence of the key in the same source.
    /// </summary>
    public OpenKey? Earlier { get; init; }

    public Entry Entry { get; } = entry;

    /// <summary>
    ///     Gets or sets a value indicating whether the value is checked but not written.
    /// </summary>
    public bool IsDropped { get; set; } = isDropped;

    /// <summary>
    ///     Gets or sets a value indicating whether a later source sets the key again, so the value isn't checked.
    /// </summary>
    public bool IsReplaced { get; set; }
}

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
///     Groups the keys of 1 object by the member they reach, directly or as colon keys.
/// </summary>
internal sealed class SectionEntries(
    ObjectContract section,
    OptionsPath path,
    bool isRoot,
    bool allowsDuplicateKeys)
{
    private const char ColonSeparator = ':';
    private const string SchemaKey = "$schema";

    private readonly Dictionary<MemberContract, MemberGroup> _groups = [];
    private readonly List<SectionItem> _items = [];
    private readonly Dictionary<string, OpenKey> _openKeys = [with(StringComparer.Ordinal)];
    private int _schemaKeySource = -1;

    /// <summary>
    ///     Gets the members, unknown keys and key errors in the order of their first key.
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
    ///     Returns the last direct value of the member, or <see langword="null"/> when no source sets it directly.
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
    ///     Determines whether the member is present and its final value isn't <see langword="null"/>.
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
        var group = GroupOf(member);

        if (!allowsDuplicateKeys && group.HasDirectKeyFrom(entry.Source))
        {
            Fail(OptionsError.DuplicateKey(path.Append(member.Key).ToString()), entry, PlaceToken.Key);
            return;
        }

        group.AddDirect(entry);
    }

    // Takes a repeated `$schema` in a type that drops unknown keys, because System.Text.Json drops it too.
    private void AddSchemaKey(Entry entry)
    {
        var schemaPath = path.Append(SchemaKey).ToString();
        bool isRepeated = _schemaKeySource == entry.Source;
        _schemaKeySource = entry.Source;

        if (isRepeated && !allowsDuplicateKeys && !section.DropsUnknownKeys)
        {
            Fail(OptionsError.DuplicateKey(schemaPath), entry, PlaceToken.Key);
        }
        else if (entry.Value.ValueKind != JsonValueKind.String)
        {
            Fail(OptionsError.TypeMismatch(schemaPath, SR.KindString, JsonKinds.Name(entry.Value.ValueKind)), entry, PlaceToken.Value);
        }
    }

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
            var keyPath = path.Append(name).ToString();
            var error = isRoot
                ? OptionsError.UnknownRootKey(keyPath, section.KeyList)
                : OptionsError.UnknownKey(keyPath, path.ToString(), section.KeyList);

            Fail(error, entry, PlaceToken.Key);
            return;
        }

        OpenKey? repeated = null;

        if (_openKeys.TryGetValue(entry.Key, out var earlier))
        {
            if (earlier.Entry.Source != entry.Source)
            {
                // Marks every occurrence of the earlier source, because the later source replaces all of them.
                for (var replaced = earlier; replaced is not null; replaced = replaced.Earlier)
                {
                    replaced.IsReplaced = true;
                }
            }
            else if (allowsDuplicateKeys || section.DropsUnknownKeys)
            {
                // Also takes a repeated key of a type that drops unknown keys, because System.Text.Json doesn't fail for it.
                earlier.IsDropped = true;
                repeated = earlier;
            }
            else
            {
                Fail(OptionsError.DuplicateKey(path.Append(entry.Key).ToString()), entry, PlaceToken.Key);
                return;
            }
        }

        OpenKey added = new(entry, isDropped: section.DropsUnknownKeys) { Earlier = repeated };
        _openKeys[entry.Key] = added;
        _items.Add(added);
    }
}
