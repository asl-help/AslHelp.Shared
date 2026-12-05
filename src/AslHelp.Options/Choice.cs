using AslHelp.Options.Contracts;
using System;
using System.Collections.Generic;

namespace AslHelp.Options;

/// <summary>
///     Provides methods that list and read the members of an enum the way an options document writes them.
/// </summary>
/// <remarks>
///     The name of a member is its C# name in kebab case, such as <c>debug-game</c> for <c>DebugGame</c>, or the name
///     from a <see cref="System.Text.Json.Serialization.JsonStringEnumMemberNameAttribute"/>. A document can also write
///     the C# name or an alias from a <see cref="ChoiceAliasAttribute"/> on the member. Names match in any ASCII letter
///     case, so <c>Info</c> and <c>INFO</c> both read as <c>info</c>, but every other character has to match exactly.
///     These methods use the settings of <see cref="OptionsReaderSettings.Default"/> and only read the aliases on the
///     members of the enum, because an alias on an option belongs to that option.
/// </remarks>
public static class Choice
{
    /// <summary>
    ///     Returns the names and aliases that a document can write for an enum.
    /// </summary>
    /// <typeparam name="TEnum">The enum whose members are the choices.</typeparam>
    /// <returns>
    ///     The name of each member, in the order the enum declares them, followed by the aliases.
    /// </returns>
    /// <exception cref="InvalidOperationException">
    ///     <typeparamref name="TEnum"/> doesn't have any members, 2 of its names are equal when letter case is ignored or
    ///     an alias stands for a value of another type.
    /// </exception>
    public static IReadOnlyList<string> GetNames<TEnum>()
        where TEnum : struct, Enum
    {
        return ChoiceNames.Get(typeof(TEnum), OptionsReaderSettings.Default).Names;
    }

    /// <summary>
    ///     Converts a name to the enum member it stands for.
    /// </summary>
    /// <typeparam name="TEnum">The enum whose members are the choices.</typeparam>
    /// <param name="text">The name to convert, in any ASCII letter case.</param>
    /// <param name="value">
    ///     When this method returns, the member that <paramref name="text"/> stands for, or the default value of
    ///     <typeparamref name="TEnum"/> if the conversion failed.
    /// </param>
    /// <returns>
    ///     <see langword="true"/> if <paramref name="text"/> stands for a member; otherwise, <see langword="false"/>,
    ///     including when <paramref name="text"/> is <see langword="null"/>.
    /// </returns>
    /// <exception cref="InvalidOperationException">
    ///     <typeparamref name="TEnum"/> doesn't have any members, 2 of its names are equal when letter case is ignored or
    ///     an alias stands for a value of another type.
    /// </exception>
    public static bool TryParse<TEnum>(
        string? text,
        out TEnum value)
        where TEnum : struct, Enum
    {
        var names = ChoiceNames.Get(typeof(TEnum), OptionsReaderSettings.Default);

        if (text is not null && names.TryGetBits(text, out ulong bits))
        {
            value = (TEnum)names.ToEnum(bits);
            return true;
        }

        value = default;
        return false;
    }
}
