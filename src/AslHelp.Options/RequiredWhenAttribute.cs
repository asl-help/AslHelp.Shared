using System;
using System.Collections.Generic;

namespace AslHelp.Options;

/// <summary>
///     Specifies that an option is required when a sibling option has 1 of the specified values.
/// </summary>
/// <param name="option">The C# name of the sibling option that decides, such as <c>nameof(Kind)</c>.</param>
/// <param name="values">
///     The values of the sibling option that make this option required. Each value is of the sibling type: an enum
///     member, a <see cref="bool"/> or a <see cref="string"/>.
/// </param>
/// <remarks>
///     <para>
///         The sibling has to be a non-flags enum, a <see cref="bool"/> or a <see cref="string"/> option of the same
///         object. An enum sibling compares by member, so a document can write the member in any ASCII letter case or
///         through an alias. A <see cref="string"/> sibling has to match exactly.
///     </para>
///     <para>
///         When the document leaves the sibling out, the reader uses the default of the sibling on a new instance. A
///         required option has to be present and not <see langword="null"/>.
///     </para>
///     <para>
///         The attribute refers to the sibling by its C# name, so a <see cref="System.Text.Json.JsonNamingPolicy"/>
///         doesn't change it. An error message contains the key of the sibling as the document writes it.
///     </para>
/// </remarks>
[AttributeUsage(AttributeTargets.Property | AttributeTargets.Field | AttributeTargets.Parameter, AllowMultiple = false, Inherited = true)]
public sealed class RequiredWhenAttribute(
    string option,
    params object[] values) : Attribute
{
    /// <summary>
    ///     Gets the C# name of the sibling option that decides.
    /// </summary>
    public string Option { get; } = option;

    /// <summary>
    ///     Gets the values of the sibling option that make this option required.
    /// </summary>
    public IReadOnlyList<object> Values { get; } = values ?? [];
}
