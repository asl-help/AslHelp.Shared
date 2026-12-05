using AslHelp.Options.Reading.Numbers;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace AslHelp.Options.Contracts;

/// <summary>
///     One name or alias of an enum member, with the bits of the member.
/// </summary>
internal sealed record ChoiceName(
    string Name,
    ulong Bits,
    bool IsAlias);

/// <summary>
///     The names, aliases and values of one enum, as one option reads them.
/// </summary>
/// <remarks>
///     <para>
///         A name is the member name converted by <see cref="OptionsReaderSettings.ChoiceNamingPolicy"/>, the member name
///         itself without a policy, or the name from a <see cref="JsonStringEnumMemberNameAttribute"/>. An alias comes
///         from a <see cref="ChoiceAliasAttribute"/> on a member or on the option. A text matches a name in any ASCII
///         letter case, so 2 names that only differ in letter case can't belong to 1 enum.
///     </para>
///     <para>
///         When <see cref="OptionsReaderSettings.AllowChoiceMemberNames"/> is on, a text also matches the C# name of a
///         member in any ASCII letter case. A name or an alias comes first, so a C# name only adds a spelling that
///         neither of them has.
///     </para>
/// </remarks>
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
        (Minimum, Maximum) = ContractBuilder.IntegerRanges[Enum.GetUnderlyingType(enumType)];
        Names = [.. entries.Select(static entry => entry.Name)];
        DisplayList = string.Join(", ", Names);

        _memberNames = memberNames;
        _bitsByName = [with(AsciiCaseComparer.Instance)];

        foreach (var entry in entries)
        {
            _bitsByName.Add(entry.Name, entry.Bits);
        }

        List<string> matchedNames = [.. Names];

        foreach (var member in memberNames)
        {
            if (!_bitsByName.ContainsKey(member.Name))
            {
                _bitsByName.Add(member.Name, member.Bits);
                matchedNames.Add(member.Name);
            }
        }

        MatchedNames = matchedNames;
    }

    /// <summary>
    ///     Gets whether a value also reads from a number of the underlying type.
    /// </summary>
    public bool AllowsNumbers { get; }

    /// <summary>
    ///     The names and aliases joined by commas, such as <c>trace, debug, info</c>.
    /// </summary>
    public string DisplayList { get; }

    /// <summary>
    ///     Gets the enum type.
    /// </summary>
    public Type EnumType { get; }

    /// <summary>
    ///     The names in member order, then the aliases.
    /// </summary>
    public IReadOnlyList<ChoiceName> Entries { get; }

    /// <summary>
    ///     Gets whether the enum has <see cref="FlagsAttribute"/>.
    /// </summary>
    public bool IsFlags { get; }

    /// <summary>
    ///     Gets whether the underlying type of the enum is signed.
    /// </summary>
    public bool IsSigned => Minimum < 0;

    /// <summary>
    ///     Gets the names, the aliases and then the C# names that <see cref="TryGetBits(string, out ulong)"/> matches.
    /// </summary>
    public IReadOnlyList<string> MatchedNames { get; }

    /// <summary>
    ///     Gets the largest value of the underlying type.
    /// </summary>
    public ulong Maximum { get; }

    /// <summary>
    ///     Gets the smallest value of the underlying type.
    /// </summary>
    public long Minimum { get; }

    /// <summary>
    ///     Gets the names in member order, then the aliases.
    /// </summary>
    public IReadOnlyList<string> Names { get; }

    /// <summary>
    ///     Returns the choices of an enum with the aliases on its own members, built once per enum and settings instance.
    /// </summary>
    /// <exception cref="InvalidOperationException">
    ///     The enum doesn't have any members, 2 of its names clash or an alias doesn't fit it.
    /// </exception>
    public static ChoiceNames Get(
        Type enumType,
        OptionsReaderSettings settings)
    {
        return settings.ChoiceNames.TryGetValue(enumType, out var names)
            ? names
            : settings.ChoiceNames.GetOrAdd(enumType, Create(enumType, settings));
    }

    /// <summary>
    ///     Returns the first name of the member with exactly these bits, else the first alias with them, or
    ///     <see langword="null"/>.
    /// </summary>
    public string? FindName(ulong bits)
    {
        return (Entries.FirstOrDefault(entry => !entry.IsAlias && entry.Bits == bits) ?? Entries.FirstOrDefault(entry => entry.Bits == bits))?.Name;
    }

    /// <summary>
    ///     Returns the bits of a value of the enum.
    /// </summary>
    public ulong ToBits(object value)
    {
        return ToBits(value, IsSigned);
    }

    /// <summary>
    ///     Returns the value of the enum with these bits.
    /// </summary>
    public object ToEnum(ulong bits)
    {
        return IsSigned ? Enum.ToObject(EnumType, unchecked((long)bits)) : Enum.ToObject(EnumType, bits);
    }

    /// <summary>
    ///     Reads 1 name, alias or C# name in any ASCII letter case.
    /// </summary>
    public bool TryGetBits(
        string text,
        out ulong bits)
    {
        return _bitsByName.TryGetValue(text, out bits);
    }

    /// <summary>
    ///     Reads a number when it lies in the range of the underlying type.
    /// </summary>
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
    ///     Reads a text the way <see cref="JsonStringEnumConverter"/> reads a string: 1 name, a whole number when the
    ///     settings take numbers, or names joined by commas, whose bits combine.
    /// </summary>
    /// <remarks>
    ///     The names around a comma can have white space. A comma can also follow the last name, such as in <c>"read, write,"</c>.
    ///     System.Text.Json reads every enum this way, also one without <see cref="FlagsAttribute"/>.
    /// </remarks>
    public bool TryParse(
        string text,
        out ulong bits)
    {
        if (TryGetBits(text, out bits) || (AllowsNumbers && TryParseNumber(text, out bits)))
        {
            return true;
        }

        bits = 0;
        string[] parts = text.Split(',');

        for (int i = 0; i < parts.Length; i++)
        {
            string part = parts[i].Trim();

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

    /// <summary>
    ///     Reads a string or a number of a document, the way <see cref="JsonStringEnumConverter"/> reads it.
    /// </summary>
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

    /// <summary>
    ///     Returns these names with the aliases an option adds through <c>[ChoiceAlias(member, alias)]</c>.
    /// </summary>
    /// <exception cref="InvalidOperationException">
    ///     An alias doesn't fit the enum or clashes with a name.
    /// </exception>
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

    /// <summary>
    ///     Writes the bits as the underlying number of the enum.
    /// </summary>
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

    // Returns the bits of the value an alias stands for. Any value of the enum type fits, also a combination of flags
    // or a number that isn't the value of any member, because the alias is the name of that value.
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

        bool isSigned = ContractBuilder.IntegerRanges[Enum.GetUnderlyingType(enumType)].Minimum < 0;
        List<ChoiceName> names = [];
        List<ChoiceName> aliases = [];
        List<ChoiceName> memberNames = [];

        foreach (var field in fields)
        {
            string label = TypeNames.Display(enumType, field.Name);
            string name = field.GetCustomAttribute<JsonStringEnumMemberNameAttribute>()?.Name
                ?? settings.ChoiceNamingPolicy?.ConvertName(field.Name)
                ?? field.Name;

            // System.Text.Json refuses an empty name on .NET Framework and takes it on .NET, so the check is done here.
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

    // Reads a whole number with an optional sign and white space around it, which System.Text.Json matches with
    // ^\s*(?:\+|\-)?[0-9]+\s*$. The \s of .NET regular expressions and string.Trim both match what char.IsWhiteSpace
    // matches. A negative number reads as a long and any other number as a ulong. Together they cover the range of every
    // underlying type.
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
