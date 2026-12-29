using System;
using System.Collections.Generic;

namespace AslHelp.Options;

/// <summary>
///     Specifies that an option is required when a sibling option has 1 of the specified values.
/// </summary>
/// <param name="option">
///     The C# name of the sibling option, such as <c>nameof(Kind)</c>. The sibling has to be an enum without
///     <see cref="FlagsAttribute"/>, a <see cref="bool"/> or a <see cref="string"/>.
/// </param>
/// <param name="values">
///     The values of the sibling option that make this option required. Each has to have the type of the sibling.
/// </param>
/// <remarks>
///     An option that is <see langword="null"/> doesn't count as set.
///     When the sibling is left out, the value it has on a new instance is compared instead.
///     A <see cref="string"/> sibling has to match a value exactly.
/// </remarks>
[AttributeUsage(AttributeTargets.Property | AttributeTargets.Field | AttributeTargets.Parameter, AllowMultiple = false, Inherited = true)]
public sealed class RequiredWhenAttribute(
    string option,
    params object[] values) : Attribute
{
    /// <summary>
    ///     Gets the C# name of the sibling option.
    /// </summary>
    public string Option { get; } = option;

    /// <summary>
    ///     Gets the values of the sibling option that make this option required.
    /// </summary>
    public IReadOnlyList<object> Values { get; } = values ?? [];
}
