using AslHelp.Options.Binding;
using System;
using System.Collections.Generic;

namespace AslHelp.Options;

/// <summary>
///     Specifies that an option is required where another option of the same document has one of the specified values.
/// </summary>
/// <param name="option">The keys of the deciding option from the root of the document, joined by dots, such as <c>output.kind</c>.</param>
/// <param name="values">The values of the deciding option that make this option required, compared ignoring case.</param>
/// <remarks>
///     <see cref="OptionsValidator.ThrowIfMissingRequired(object, string)"/> reads the mark beside the C#
///     <see langword="required"/> keyword, so an option that only some kinds of a document read is required of those
///     kinds alone. A deciding option of an enum type compares by member, so a value matches through any spelling
///     <see cref="Choice"/> reads, an alias included.
/// </remarks>
[AttributeUsage(AttributeTargets.Property | AttributeTargets.Field, AllowMultiple = false, Inherited = false)]
public sealed class RequiredWhenAttribute(
    string option,
    params string[] values) : Attribute
{
    /// <summary>
    ///     Gets the keys of the deciding option from the root of the document, joined by dots.
    /// </summary>
    public string Option { get; } = option;

    /// <summary>
    ///     Gets the values of the deciding option that make this option required.
    /// </summary>
    public IReadOnlyList<string> Values { get; } = values;
}
