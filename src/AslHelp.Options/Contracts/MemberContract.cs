using System.Collections.Generic;
using System.Text.Json.Serialization.Metadata;

namespace AslHelp.Options.Contracts;

/// <summary>
///     1 option of a section, with its key, type and rules.
/// </summary>
internal sealed class MemberContract(
    string key,
    string memberName,
    string label,
    JsonPropertyInfo property,
    TypeContract type,
    bool isNullable,
    bool isRequired,
    bool isPopulated)
{
    /// <summary>
    ///     The validation attributes that aren't read as declarations, in the order they're declared.
    /// </summary>
    public IReadOnlyList<AttributeRule> AttributeRules { get; init; } = [];

    /// <summary>
    ///     <c>[MinLength]</c> and <c>[MaxLength]</c>, on the member's own value.
    /// </summary>
    public IReadOnlyList<CountRule> CountRules { get; init; } = [];

    public string? Description { get; init; }

    /// <summary>
    ///     Whether the member takes <see langword="null"/>.
    /// </summary>
    public bool IsNullable { get; } = isNullable;

    /// <summary>
    ///     Whether the document fills the object that the getter returns instead of replacing it.
    /// </summary>
    public bool IsPopulated { get; } = isPopulated;

    /// <summary>
    ///     Whether the member is required by C# <see langword="required"/>, <c>[JsonRequired]</c> or a constructor
    ///     parameter without a default.
    /// </summary>
    public bool IsRequired { get; } = isRequired;

    /// <summary>
    ///     <c>[Range]</c>, <c>[StringLength]</c> and <c>[RegularExpression]</c>, checked on each innermost value.
    /// </summary>
    public IReadOnlyList<ValueRule> ItemRules { get; init; } = [];

    public string Key { get; } = key;

    /// <summary>
    ///     The type and member name for the message of a contract error, such as <c>Widget.Size</c>.
    /// </summary>
    public string Label { get; } = label;

    /// <summary>
    ///     The C# name of the member, such as <c>Size</c>, which <see cref="RequiredWhenAttribute"/> and
    ///     <see cref="RequiredAnyOfAttribute"/> point at.
    /// </summary>
    public string MemberName { get; } = memberName;

    public JsonPropertyInfo Property { get; } = property;

    public RequiredRule? Required { get; init; }

    public RequiredWhenRule? RequiredWhen { get; set; }

    /// <summary>
    ///     Whether the object that a populated member returns on a new instance contains items.
    /// </summary>
    public bool StartsWithItems { get; init; }

    public TypeContract Type { get; } = type;
}

/// <summary>
///     <c>[RequiredWhen]</c>, with its values in the form the pass compares.
/// </summary>
/// <param name="Decider">The sibling option that decides.</param>
/// <param name="Values">
///     The values that make the member required: enum bits as <see cref="ulong"/>, a <see cref="bool"/> or a
///     <see cref="string"/>.
/// </param>
/// <param name="DefaultMatches">Whether the default of the sibling on a new instance is 1 of the values.</param>
/// <param name="ValueTexts">The values as a message writes them, joined by commas, such as <c>"file"</c>.</param>
internal sealed record RequiredWhenRule(
    MemberContract Decider,
    IReadOnlyList<object> Values,
    bool DefaultMatches,
    string ValueTexts);
