using System.Collections.Generic;
using System.Text.Json.Serialization.Metadata;

namespace AslHelp.Options.Contracts;

/// <summary>
///     Represents an option of a section.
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
    ///     Gets the rules of the validation attributes that run on the bound value.
    /// </summary>
    public IReadOnlyList<AttributeRule> AttributeRules { get; init; } = [];

    /// <summary>
    ///     Gets the rules of <c>[MinLength]</c> and <c>[MaxLength]</c>, which apply to the value itself.
    /// </summary>
    public IReadOnlyList<CountRule> CountRules { get; init; } = [];

    public string? Description { get; init; }

    public bool IsNullable { get; } = isNullable;

    /// <summary>
    ///     Gets a value indicating whether the document fills the object that the getter returns instead of replacing
    ///     it.
    /// </summary>
    public bool IsPopulated { get; } = isPopulated;

    /// <summary>
    ///     Gets a value indicating whether System.Text.Json fails for a document without the member.
    /// </summary>
    public bool IsRequired { get; } = isRequired;

    /// <summary>
    ///     Gets the rules of <c>[Range]</c>, <c>[StringLength]</c> and <c>[RegularExpression]</c>, which apply to each
    ///     innermost value.
    /// </summary>
    public IReadOnlyList<ValueRule> ItemRules { get; init; } = [];

    public string Key { get; } = key;

    /// <summary>
    ///     Gets the type and member name for a contract error, such as <c>Widget.Size</c>.
    /// </summary>
    public string Label { get; } = label;

    /// <summary>
    ///     Gets the C# name, as used in <see cref="RequiredWhenAttribute"/> and <see cref="RequiredAnyOfAttribute"/>.
    /// </summary>
    public string MemberName { get; } = memberName;

    public JsonPropertyInfo Property { get; } = property;

    public RequiredRule? Required { get; init; }

    public RequiredWhenRule? RequiredWhen { get; set; }

    /// <summary>
    ///     Gets a value indicating whether the object of a populated member contains items on a new instance.
    /// </summary>
    public bool StartsWithItems { get; init; }

    public TypeContract Type { get; } = type;
}

/// <summary>
///     Represents a <c>[RequiredWhen]</c>.
/// </summary>
/// <param name="Decider">The sibling option that decides.</param>
/// <param name="Values">The values that require the member, as enum bits, a <see cref="bool"/> or a <see cref="string"/>.</param>
/// <param name="DefaultMatches">Whether the default of the sibling is one of the values.</param>
/// <param name="ValueTexts">The values for a message, such as <c>"file" or "console"</c>.</param>
internal sealed record RequiredWhenRule(
    MemberContract Decider,
    IReadOnlyList<object> Values,
    bool DefaultMatches,
    string ValueTexts);
