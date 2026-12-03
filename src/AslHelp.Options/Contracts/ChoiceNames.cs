using System;
using System.Collections.Generic;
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
///     A name is the kebab case of the member name, or the name a <see cref="JsonStringEnumMemberNameAttribute"/> gives
///     it. An alias comes from a <see cref="ChoiceAliasAttribute"/> on the member or on the option. A text matches a
///     name in any ASCII letter case, so two names that only differ in letter case can't belong to one enum.
/// </remarks>
internal sealed class ChoiceNames
{
    private readonly Dictionary<string, ulong> _bitsByName;

    private ChoiceNames(
        Type enumType,
        IReadOnlyList<ChoiceName> entries)
    {
        EnumType = enumType;
        Entries = entries;
        IsFlags = enumType.IsDefined(typeof(FlagsAttribute), inherit: false);
        IsSigned = IsSignedEnum(enumType);
        Names = [.. entries.Select(static entry => entry.Name)];
        DisplayList = string.Join(", ", Names);

        _bitsByName = [with(AsciiCaseComparer.Instance)];

        foreach (var entry in entries)
        {
            _bitsByName.Add(entry.Name, entry.Bits);
        }
    }

    /// <summary>
    ///     The names and aliases joined by commas, such as <c>trace, debug, info</c>.
    /// </summary>
    public string DisplayList { get; }

    public Type EnumType { get; }

    /// <summary>
    ///     The names in member order, then the aliases.
    /// </summary>
    public IReadOnlyList<ChoiceName> Entries { get; }

    public bool IsFlags { get; }

    public bool IsSigned { get; }

    public IReadOnlyList<string> Names { get; }

    /// <summary>
    ///     Returns the choices of an enum with the aliases on its own members, built once per enum and settings instance.
    /// </summary>
    /// <exception cref="InvalidOperationException">
    ///     The enum has no members, or two of its names clash.
    /// </exception>
    public static ChoiceNames Get(
        Type enumType,
        OptionsReaderSettings settings)
    {
        return settings.ChoiceNames.TryGetValue(enumType, out var names)
            ? names
            : settings.ChoiceNames.GetOrAdd(enumType, Create(enumType));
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

            if (alias.Member.GetType() != EnumType || !Entries.Any(entry => entry.Bits == ToBits(alias.Member)))
            {
                throw new InvalidOperationException(SR.FormatContractAliasMemberNotInEnum(optionLabel, alias.Member, TypeNames.Display(EnumType)));
            }

            entries.Add(new(ValidAlias(alias.Alias, optionLabel), ToBits(alias.Member), IsAlias: true));
        }

        return new(EnumType, ThrowIfClashing(entries, optionLabel));
    }

    public bool TryGetBits(
        string text,
        out ulong bits)
    {
        return _bitsByName.TryGetValue(text, out bits);
    }

    public object ToEnum(ulong bits)
    {
        return IsSigned ? Enum.ToObject(EnumType, unchecked((long)bits)) : Enum.ToObject(EnumType, bits);
    }

    public ulong ToBits(object value)
    {
        return ToBits(value, IsSigned);
    }

    /// <summary>
    ///     Returns the first name of the member with exactly these bits, or <see langword="null"/>.
    /// </summary>
    public string? FindName(ulong bits)
    {
        return Entries.FirstOrDefault(entry => !entry.IsAlias && entry.Bits == bits)?.Name;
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

    private static ChoiceNames Create(Type enumType)
    {
        var fields = enumType.GetFields(BindingFlags.Public | BindingFlags.Static);

        if (fields.Length == 0)
        {
            throw new InvalidOperationException(SR.FormatContractEnumWithoutMembers(TypeNames.Display(enumType)));
        }

        bool isSigned = IsSignedEnum(enumType);
        List<ChoiceName> names = [];
        List<ChoiceName> aliases = [];

        foreach (var field in fields)
        {
            string label = TypeNames.Display(enumType, field.Name);
            string name = field.GetCustomAttribute<JsonStringEnumMemberNameAttribute>()?.Name
                ?? JsonNamingPolicy.KebabCaseLower.ConvertName(field.Name);

            // System.Text.Json refuses an empty name on .NET Framework and takes it on .NET, so the check is done here.
            if (string.IsNullOrWhiteSpace(name))
            {
                throw new InvalidOperationException(SR.FormatContractChoiceNameEmpty(label));
            }

            ulong bits = ToBits(field.GetValue(null)!, isSigned);

            names.Add(new(name, bits, IsAlias: false));

            foreach (var alias in field.GetCustomAttributes<ChoiceAliasAttribute>())
            {
                if (alias.Member is not null)
                {
                    throw new InvalidOperationException(SR.FormatContractAliasWithMemberOnEnum(label, alias.Alias));
                }

                aliases.Add(new(ValidAlias(alias.Alias, label), bits, IsAlias: true));
            }
        }

        return new(enumType, ThrowIfClashing([.. names, .. aliases], TypeNames.Display(enumType)));
    }

    private static bool IsSignedEnum(Type enumType)
    {
        return Type.GetTypeCode(Enum.GetUnderlyingType(enumType)) is TypeCode.SByte or TypeCode.Int16 or TypeCode.Int32 or TypeCode.Int64;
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
}
