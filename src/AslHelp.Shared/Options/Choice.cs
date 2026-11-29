using System;
using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Reflection;
using System.Text.Json;

namespace AslHelp.Options;

/// <summary>
///     Provides methods that read and name the members of an enum the way an options document spells them.
/// </summary>
/// <remarks>
///     A member is spelled as the kebab case of its name, such as <c>debug-game</c> for <c>DebugGame</c>, or as the
///     alias a <see cref="ChoiceAliasAttribute"/> on the member adds. A spelling matches ignoring case. An options type
///     declares a choice as a property of the enum type, which the binder reads through these spellings.
/// </remarks>
public static class Choice
{
    /// <summary>
    ///     Returns every spelling of the members of an enum.
    /// </summary>
    /// <typeparam name="TEnum">The enum whose members are the choices.</typeparam>
    /// <returns>
    ///     The kebab-case name of each member, in the order of the enum, followed by the aliases.
    /// </returns>
    public static string[] GetNames<TEnum>()
        where TEnum : struct, Enum
    {
        return [.. GetNames(typeof(TEnum))];
    }

    /// <summary>
    ///     Converts a spelling to the enum member it names.
    /// </summary>
    /// <typeparam name="TEnum">The enum whose members are the choices.</typeparam>
    /// <param name="text">The spelling to convert.</param>
    /// <param name="value">
    ///     When this method returns, the member <paramref name="text"/> names, if it names one; otherwise, the default
    ///     value of <typeparamref name="TEnum"/>.
    /// </param>
    /// <returns>
    ///     <see langword="true"/> if <paramref name="text"/> names a member; otherwise, <see langword="false"/>.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="text"/> is <see langword="null"/>.
    /// </exception>
    public static bool TryParse<TEnum>(string text, out TEnum value)
        where TEnum : struct, Enum
    {
        ArgumentNullException.ThrowIfNull(text);

        if (TryParse(typeof(TEnum), text, out object? member))
        {
            value = (TEnum)member;
            return true;
        }

        value = default;
        return false;
    }

    internal static string? GetAlias<TEnum>(TEnum value)
        where TEnum : struct, Enum
    {
        return ChoiceNames.Get(typeof(TEnum)).Aliases.FirstOrDefault(alias => value.Equals(alias.Value)).Name;
    }

    internal static string GetDisplayList(Type enumType)
    {
        return ChoiceNames.Get(enumType).DisplayList;
    }

    // Returns the kebab-case name of a member, or null for a value no member of the enum has.
    internal static string? GetName(Type enumType, object value)
    {
        var names = ChoiceNames.Get(enumType);
        int index = Array.IndexOf(names.Values, value);

        return index >= 0 ? names.Spellings[index] : null;
    }

    // Returns the cached spellings, which a caller must not change.
    internal static string[] GetNames(Type enumType)
    {
        return ChoiceNames.Get(enumType).Spellings;
    }

    internal static bool TryParse(Type enumType, string text, [NotNullWhen(true)] out object? value)
    {
        var names = ChoiceNames.Get(enumType);

        for (int i = 0; i < names.Values.Length; i++)
        {
            if (string.Equals(text, names.Spellings[i], StringComparison.OrdinalIgnoreCase))
            {
                value = names.Values[i];
                return true;
            }
        }

        foreach (var (name, member) in names.Aliases)
        {
            if (string.Equals(text, name, StringComparison.OrdinalIgnoreCase))
            {
                value = member;
                return true;
            }
        }

        value = null;
        return false;
    }
}

// Holds the members of an enum with their kebab-case names first and their aliases after them, in `Spellings`.
file sealed record ChoiceNames(
    (string Name, object Value)[] Aliases,
    string DisplayList,
    string[] Spellings,
    object[] Values)
{
    private static readonly ConcurrentDictionary<Type, ChoiceNames> _names = new();

    public static ChoiceNames Get(Type enumType)
    {
        return _names.GetOrAdd(enumType, static enumType => Create(enumType));
    }

    private static ChoiceNames Create(Type enumType)
    {
        var fields = enumType.GetFields(BindingFlags.Public | BindingFlags.Static);

        object[] values = [.. fields.Select(static field => field.GetValue(null)!)];
        (string Name, object Value)[] aliases =
        [
            .. fields
                .Select(static field => (Name: field.GetCustomAttribute<ChoiceAliasAttribute>()?.Alias, Value: field.GetValue(null)!))
                .Where(static alias => alias.Name is not null)
                .Select(static alias => (alias.Name!, alias.Value)),
        ];

        string[] spellings =
        [
            .. fields.Select(static field => JsonNamingPolicy.KebabCaseLower.ConvertName(field.Name)),
            .. aliases.Select(static alias => alias.Name),
        ];

        return new(aliases, string.Join(", ", spellings.Select(static spelling => $"\"{spelling}\"")), spellings, values);
    }
}
