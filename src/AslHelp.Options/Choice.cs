using AslHelp.Options.Contracts;
using System;
using System.Collections.Generic;

namespace AslHelp.Options;

/// <summary>
///     Provides methods that list and read the members of an enum as an options document writes them.
/// </summary>
/// <remarks>
///     The methods use <see cref="OptionsReaderSettings.Default"/>.
///     A <see cref="ChoiceAliasAttribute"/> on an option isn't included, because it only applies to that option.
/// </remarks>
public static class Choice
{
    /// <summary>
    ///     Returns the names and aliases that a document can write for an enum.
    /// </summary>
    /// <typeparam name="TEnum">The type of the enum.</typeparam>
    /// <returns>
    ///     The name of each member in the order the enum declares them, followed by the aliases.
    /// </returns>
    /// <exception cref="InvalidOperationException">
    ///     <typeparamref name="TEnum"/> doesn't have any members, has a name or an alias that is empty or white space,
    ///     has a name or alias that is used twice when letter case is ignored, or has an alias for a value of another
    ///     type.
    /// </exception>
    public static IReadOnlyList<string> GetNames<TEnum>()
        where TEnum : struct, Enum
    {
        return ChoiceNames.Get(typeof(TEnum), OptionsReaderSettings.Default).Names;
    }

    /// <summary>
    ///     Converts a name or an alias to the enum value it stands for.
    /// </summary>
    /// <typeparam name="TEnum">The type of the enum.</typeparam>
    /// <param name="text">The name, alias or C# name to convert, in any ASCII letter case.</param>
    /// <param name="value">
    ///     The enum value if the conversion succeeds, or the default value of <typeparamref name="TEnum"/> for a
    ///     failure.
    /// </param>
    /// <returns>
    ///     <see langword="true"/> if <paramref name="text"/> stands for a value of the enum, or <see langword="false"/>
    ///     for any other text or <see langword="null"/>.
    /// </returns>
    /// <exception cref="InvalidOperationException">
    ///     <typeparamref name="TEnum"/> doesn't have any members, has a name or an alias that is empty or white space,
    ///     has a name or alias that is used twice when letter case is ignored, or has an alias for a value of another
    ///     type.
    /// </exception>
    /// <remarks>
    ///     A number or a list joined by commas isn't converted.
    /// </remarks>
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
