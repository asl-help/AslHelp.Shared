using AslHelp.Options;
using System;
using System.Collections.Generic;
using System.Text.Json.Serialization.Metadata;

namespace AslHelp.Options.Binding;

/// <summary>
///     Represents a member the serializer binds on an options type.
/// </summary>
/// <remarks>
///     The key is the serializer's own, so a member renamed with <c>[JsonPropertyName]</c> reads under that name and
///     every other member under its camel-case name, exactly as a document binds and a schema spells it.
/// </remarks>
public sealed class OptionMember
{
    internal OptionMember(
        JsonPropertyInfo property,
        bool isRequired,
        RequiredWhenAttribute? requiredWhen,
        IReadOnlyList<OptionValidationAttribute> validators)
    {
        Property = property;
        IsRequired = isRequired;
        RequiredWhen = requiredWhen;
        Validators = validators;
    }

    /// <summary>
    ///     Gets the key the document writes the member with.
    /// </summary>
    public string Key => Property.Name;

    internal bool CanGet => Property.Get is not null;

    // Holds whether the member binds through a converter of its own, which takes whatever it reads.
    internal bool HasCustomConverter => Property.CustomConverter is not null;

    internal bool IsRequired { get; }

    internal JsonPropertyInfo Property { get; }

    internal RequiredWhenAttribute? RequiredWhen { get; }

    internal Type Type => Property.PropertyType;

    internal IReadOnlyList<OptionValidationAttribute> Validators { get; }

    internal object? Get(object options)
    {
        return Property.Get!(options);
    }
}
