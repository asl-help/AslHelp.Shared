using AslHelp.Options.Numbers;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace AslHelp.Options.Contracts;

/// <summary>
///     Represents a name or alias, with the bits of the enum value it stands for.
/// </summary>
internal sealed record ChoiceName(
    string Name,
    ulong Bits,
    bool IsAlias);

/// <summary>
///     Represents the names, aliases and values of an enum.
/// </summary>
internal sealed class ChoiceNames
{
    private readonly Dictionary<string, ulong> _bitsByName;
    private readonly IReadOnlyList<ChoiceName> _memberNames;

    private ChoiceNames(
        Type enumType,
        IReadOnlyList<ChoiceName> entries,
        IReadOnlyList<ChoiceName> memberNames,
        bool allowsNumbers)
    {
        EnumType = enumType;
        Entries = entries;
        AllowsNumbers = allowsNumbers;
        IsFlags = enumType.IsDefined(typeof(FlagsAttribute), inherit: false);
        (Minimum, Maximum) = IntegerContract.Ranges[Enum.GetUnderlyingType(enumType)];
        Names = [.. entries.Select(static entry => entry.Name)];
        DisplayList = string.Join(", ", Names);

        _memberNames = memberNames;
        _bitsByName = [with(AsciiCaseComparer.Instance)];

        foreach (var entry in entries)
        {
            _bitsByName.Add(entry.Name, entry.Bits);
        }

        foreach (var member in memberNames)
        {
            // Skips a C# name that matches a name or alias, because the name or alias takes precedence.
            if (!_bitsByName.ContainsKey(member.Name))
            {
                _bitsByName.Add(member.Name, member.Bits);
            }
        }
    }

    public bool AllowsNumbers { get; }

    public string DisplayList { get; }

    public Type EnumType { get; }

    /// <summary>
    ///     Gets the names in member order, then the aliases.
    /// </summary>
    public IReadOnlyList<ChoiceName> Entries { get; }

    public bool IsFlags { get; }

    public bool IsSigned => Minimum < 0;

    /// <summary>
    ///     Gets the largest value of the underlying type.
    /// </summary>
    public ulong Maximum { get; }

    /// <summary>
    ///     Gets the smallest value of the underlying type.
    /// </summary>
    public long Minimum { get; }

    public IReadOnlyList<string> Names { get; }

    public static ChoiceNames Get(
        Type enumType,
        OptionsReaderSettings settings)
    {
        return settings.ChoiceNames.TryGetValue(enumType, out var names)
            ? names
            : settings.ChoiceNames.GetOrAdd(enumType, Create(enumType, settings));
    }

    /// <summary>
    ///     Returns the first member name with these bits, or else the first alias, or <see langword="null"/>.
    /// </summary>
    public string? FindName(ulong bits)
    {
        return (Entries.FirstOrDefault(entry => !entry.IsAlias && entry.Bits == bits) ?? Entries.FirstOrDefault(entry => entry.Bits == bits))?.Name;
    }

    public ulong ToBits(object value)
    {
        return ToBits(value, IsSigned);
    }

    public object ToEnum(ulong bits)
    {
        return IsSigned ? Enum.ToObject(EnumType, unchecked((long)bits)) : Enum.ToObject(EnumType, bits);
    }

    public bool TryGetBits(
        string text,
        out ulong bits)
    {
        return _bitsByName.TryGetValue(text, out bits);
    }

    public bool TryGetBits(
        WholeNumber number,
        out ulong bits)
    {
        if (!number.IsBetween(Minimum, Maximum))
        {
            bits = 0;
            return false;
        }

        bits = number.IsNegative ? unchecked((ulong)number.ToInt64()) : number.Magnitude;
        return true;
    }

    /// <summary>
    ///     Reads a name, a number or names joined by commas, as <see cref="JsonStringEnumConverter"/> does.
    /// </summary>
    public bool TryParse(
        string text,
        out ulong bits)
    {
        if (TryGetBits(text, out bits) || (AllowsNumbers && TryParseNumber(text, out bits)))
        {
            return true;
        }

        bits = 0;
        // Combines names for any enum, because System.Text.Json doesn't require `FlagsAttribute`.
        string[] parts = text.Split(',');

        for (int i = 0; i < parts.Length; i++)
        {
            string part = parts[i].Trim();

            // Allows a comma after the last name, as System.Text.Json does.
            if (part.Length == 0 && i > 0 && i == parts.Length - 1)
            {
                break;
            }

            if (!TryGetBits(part, out ulong partBits))
            {
                bits = 0;
                return false;
            }

            bits |= partBits;
        }

        return true;
    }

    public bool TryRead(
        JsonElement value,
        out ulong bits)
    {
        switch (value.ValueKind)
        {
            case JsonValueKind.String:
            {
                return TryParse(value.GetString()!, out bits);
            }
            case JsonValueKind.Number when AllowsNumbers
                && WholeNumber.TryReadNumber(value.GetRawText().AsSpan(), out var number) == WholeNumberStatus.Ok:
            {
                return TryGetBits(number, out bits);
            }
            default:
            {
                bits = 0;
                return false;
            }
        }
    }

    public ChoiceNames WithOptionAliases(
        IReadOnlyList<ChoiceAliasAttribute> aliases,
        string optionLabel)
    {
        if (aliases.Count == 0)
        {
            return this;
        }

        List<ChoiceName> entries = [.. Entries];

        foreach (var alias in aliases)
        {
            if (alias.Member is null)
            {
                throw new InvalidOperationException(SR.FormatContractAliasNeedsMember(optionLabel, alias.Alias));
            }

            entries.Add(new(ValidAlias(alias.Alias, optionLabel), AliasBits(alias.Member, EnumType, IsSigned, optionLabel), IsAlias: true));
        }

        return new(EnumType, ThrowIfClashing(entries, optionLabel), _memberNames, AllowsNumbers);
    }

    public void WriteNumber(
        Utf8JsonWriter writer,
        ulong bits)
    {
        if (IsSigned)
        {
            writer.WriteNumberValue(unchecked((long)bits));
        }
        else
        {
            writer.WriteNumberValue(bits);
        }
    }

    // Takes any value of the enum type, because an alias can stand for a combination of flags.
    private static ulong AliasBits(
        object member,
        Type enumType,
        bool isSigned,
        string label)
    {
        return member.GetType() == enumType
            ? ToBits(member, isSigned)
            : throw new InvalidOperationException(SR.FormatContractAliasOfAnotherType(label, member, TypeNames.Display(enumType)));
    }

    private static ChoiceNames Create(
        Type enumType,
        OptionsReaderSettings settings)
    {
        var fields = enumType.GetFields(BindingFlags.Public | BindingFlags.Static);

        if (fields.Length == 0)
        {
            throw new InvalidOperationException(SR.FormatContractEnumWithoutMembers(TypeNames.Display(enumType)));
        }

        bool isSigned = IntegerContract.Ranges[Enum.GetUnderlyingType(enumType)].Minimum < 0;
        List<ChoiceName> names = [];
        List<ChoiceName> aliases = [];
        List<ChoiceName> memberNames = [];

        foreach (var field in fields)
        {
            string label = TypeNames.Display(enumType, field.Name);
            string name = field.GetCustomAttribute<JsonStringEnumMemberNameAttribute>()?.Name
                ?? settings.ChoiceNamingPolicy?.ConvertName(field.Name)
                ?? field.Name;

            // Throws for an empty name, because System.Text.Json only throws for it on .NET Framework.
            if (string.IsNullOrWhiteSpace(name))
            {
                throw new InvalidOperationException(SR.FormatContractChoiceNameEmpty(label));
            }

            ulong bits = ToBits(field.GetValue(null)!, isSigned);

            names.Add(new(name, bits, IsAlias: false));

            if (settings.AllowChoiceMemberNames)
            {
                memberNames.Add(new(field.Name, bits, IsAlias: false));
            }

            foreach (var alias in field.GetCustomAttributes<ChoiceAliasAttribute>())
            {
                ulong aliasBits = alias.Member is null ? bits : AliasBits(alias.Member, enumType, isSigned, label);
                aliases.Add(new(ValidAlias(alias.Alias, label), aliasBits, IsAlias: true));
            }
        }

        return new(enumType, ThrowIfClashing([.. names, .. aliases], TypeNames.Display(enumType)), memberNames, settings.AllowChoiceNumbers);
    }

    private static List<ChoiceName> ThrowIfClashing(
        List<ChoiceName> entries,
        string label)
    {
        Dictionary<string, string> seen = [with(AsciiCaseComparer.Instance)];

        foreach (var entry in entries)
        {
            if (seen.TryGetValue(entry.Name, out string? taken))
            {
                throw new InvalidOperationException(SR.FormatContractChoiceNameClash(label, entry.Name, taken));
            }

            seen.Add(entry.Name, entry.Name);
        }

        return entries;
    }

    private static ulong ToBits(
        object value,
        bool isSigned)
    {
        return isSigned ? unchecked((ulong)Convert.ToInt64(value, null)) : Convert.ToUInt64(value, null);
    }

    private static string ValidAlias(
        string alias,
        string label)
    {
        return string.IsNullOrWhiteSpace(alias)
            ? throw new InvalidOperationException(SR.FormatContractAliasEmpty(label))
            : alias;
    }

    // Takes the same text as System.Text.Json, which matches `^\s*(?:\+|\-)?[0-9]+\s*$`.
    private bool TryParseNumber(
        string text,
        out ulong bits)
    {
        string trimmed = text.Trim();

        if (trimmed.Length > 0 && trimmed[0] == '-')
        {
            if (long.TryParse(trimmed, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out long signed))
            {
                return TryGetBits(new WholeNumber(signed < 0, unchecked((ulong)-signed)), out bits);
            }
        }
        else if (ulong.TryParse(trimmed, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out ulong magnitude))
        {
            return TryGetBits(new WholeNumber(IsNegative: false, magnitude), out bits);
        }

        bits = 0;
        return false;
    }
}
