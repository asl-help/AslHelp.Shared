using Microsoft.CodeAnalysis;

namespace AslHelp.Options.Analyzers;

/// <summary>
///     The attribute and type symbols that the checks compare against, resolved once per compilation.
/// </summary>
/// <remarks>
///     A symbol is <see langword="null"/> when the compilation doesn't reference its assembly. A check doesn't match
///     anything against it then.
/// </remarks>
internal sealed class KnownSymbols(
    Compilation compilation,
    INamedTypeSymbol optionsAttribute)
{
    // JsonObjectCreationHandling.Populate is 1.
    private const int Populate = 1;

    public INamedTypeSymbol? AsyncEnumerable { get; } = compilation.GetTypeByMetadataName("System.Collections.Generic.IAsyncEnumerable`1");

    public INamedTypeSymbol? AttributeUsageAttribute { get; } = compilation.GetTypeByMetadataName("System.AttributeUsageAttribute");

    public INamedTypeSymbol? ChoiceAliasAttribute { get; } = compilation.GetTypeByMetadataName("AslHelp.Options.ChoiceAliasAttribute");

    public INamedTypeSymbol? DateOnly { get; } = compilation.GetTypeByMetadataName("System.DateOnly");

    public INamedTypeSymbol? DateTimeOffset { get; } = compilation.GetTypeByMetadataName("System.DateTimeOffset");

    public INamedTypeSymbol? Dictionary { get; } = compilation.GetTypeByMetadataName("System.Collections.IDictionary");

    public INamedTypeSymbol? FlagsAttribute { get; } = compilation.GetTypeByMetadataName("System.FlagsAttribute");

    public INamedTypeSymbol? GenericDictionary { get; } = compilation.GetTypeByMetadataName("System.Collections.Generic.IDictionary`2");

    public INamedTypeSymbol? Guid { get; } = compilation.GetTypeByMetadataName("System.Guid");

    public INamedTypeSymbol? Half { get; } = compilation.GetTypeByMetadataName("System.Half");

    public INamedTypeSymbol? Int128 { get; } = compilation.GetTypeByMetadataName("System.Int128");

    public INamedTypeSymbol? JsonConstructorAttribute { get; } =
        compilation.GetTypeByMetadataName("System.Text.Json.Serialization.JsonConstructorAttribute");

    public INamedTypeSymbol? JsonConverterAttribute { get; } =
        compilation.GetTypeByMetadataName("System.Text.Json.Serialization.JsonConverterAttribute");

    public INamedTypeSymbol? JsonDerivedTypeAttribute { get; } =
        compilation.GetTypeByMetadataName("System.Text.Json.Serialization.JsonDerivedTypeAttribute");

    public INamedTypeSymbol? JsonDocument { get; } = compilation.GetTypeByMetadataName("System.Text.Json.JsonDocument");

    public INamedTypeSymbol? JsonElement { get; } = compilation.GetTypeByMetadataName("System.Text.Json.JsonElement");

    public INamedTypeSymbol? JsonExtensionDataAttribute { get; } =
        compilation.GetTypeByMetadataName("System.Text.Json.Serialization.JsonExtensionDataAttribute");

    public INamedTypeSymbol? JsonIgnoreAttribute { get; } =
        compilation.GetTypeByMetadataName("System.Text.Json.Serialization.JsonIgnoreAttribute");

    public INamedTypeSymbol? JsonIncludeAttribute { get; } =
        compilation.GetTypeByMetadataName("System.Text.Json.Serialization.JsonIncludeAttribute");

    public INamedTypeSymbol? JsonNode { get; } = compilation.GetTypeByMetadataName("System.Text.Json.Nodes.JsonNode");

    public INamedTypeSymbol? JsonNumberHandlingAttribute { get; } =
        compilation.GetTypeByMetadataName("System.Text.Json.Serialization.JsonNumberHandlingAttribute");

    public INamedTypeSymbol? JsonObjectCreationHandlingAttribute { get; } =
        compilation.GetTypeByMetadataName("System.Text.Json.Serialization.JsonObjectCreationHandlingAttribute");

    public INamedTypeSymbol? JsonPolymorphicAttribute { get; } =
        compilation.GetTypeByMetadataName("System.Text.Json.Serialization.JsonPolymorphicAttribute");

    public INamedTypeSymbol? JsonPropertyNameAttribute { get; } =
        compilation.GetTypeByMetadataName("System.Text.Json.Serialization.JsonPropertyNameAttribute");

    public INamedTypeSymbol? JsonRequiredAttribute { get; } =
        compilation.GetTypeByMetadataName("System.Text.Json.Serialization.JsonRequiredAttribute");

    public INamedTypeSymbol? JsonStringEnumMemberNameAttribute { get; } =
        compilation.GetTypeByMetadataName("System.Text.Json.Serialization.JsonStringEnumMemberNameAttribute");

    public INamedTypeSymbol? MaxLengthAttribute { get; } =
        compilation.GetTypeByMetadataName("System.ComponentModel.DataAnnotations.MaxLengthAttribute");

    public INamedTypeSymbol? Memory { get; } = compilation.GetTypeByMetadataName("System.Memory`1");

    public INamedTypeSymbol? MinLengthAttribute { get; } =
        compilation.GetTypeByMetadataName("System.ComponentModel.DataAnnotations.MinLengthAttribute");

    public INamedTypeSymbol OptionsAttribute { get; } = optionsAttribute;

    public INamedTypeSymbol? RangeAttribute { get; } = compilation.GetTypeByMetadataName("System.ComponentModel.DataAnnotations.RangeAttribute");

    public INamedTypeSymbol? ReadOnlyDictionary { get; } = compilation.GetTypeByMetadataName("System.Collections.Generic.IReadOnlyDictionary`2");

    public INamedTypeSymbol? ReadOnlyMemory { get; } = compilation.GetTypeByMetadataName("System.ReadOnlyMemory`1");

    public INamedTypeSymbol? RegularExpressionAttribute { get; } =
        compilation.GetTypeByMetadataName("System.ComponentModel.DataAnnotations.RegularExpressionAttribute");

    public INamedTypeSymbol? RequiredAnyOfAttribute { get; } = compilation.GetTypeByMetadataName("AslHelp.Options.RequiredAnyOfAttribute");

    public INamedTypeSymbol? RequiredWhenAttribute { get; } = compilation.GetTypeByMetadataName("AslHelp.Options.RequiredWhenAttribute");

    public INamedTypeSymbol? StringLengthAttribute { get; } =
        compilation.GetTypeByMetadataName("System.ComponentModel.DataAnnotations.StringLengthAttribute");

    public INamedTypeSymbol? TimeOnly { get; } = compilation.GetTypeByMetadataName("System.TimeOnly");

    public INamedTypeSymbol? TimeSpan { get; } = compilation.GetTypeByMetadataName("System.TimeSpan");

    public INamedTypeSymbol? UInt128 { get; } = compilation.GetTypeByMetadataName("System.UInt128");

    public INamedTypeSymbol? Uri { get; } = compilation.GetTypeByMetadataName("System.Uri");

    public INamedTypeSymbol? Version { get; } = compilation.GetTypeByMetadataName("System.Version");

    /// <summary>
    ///     Returns the first attribute of a known attribute class on a symbol, or <see langword="null"/>.
    /// </summary>
    public static AttributeData? Find(
        ISymbol symbol,
        INamedTypeSymbol? attributeClass)
    {
        if (attributeClass is null)
        {
            return null;
        }

        foreach (var attribute in symbol.GetAttributes())
        {
            if (SymbolEqualityComparer.Default.Equals(attribute.AttributeClass, attributeClass))
            {
                return attribute;
            }
        }

        return null;
    }

    /// <summary>
    ///     Returns the value of a named argument of an attribute, or <see langword="null"/> when the attribute doesn't set it.
    /// </summary>
    public static TypedConstant? FindNamed(
        AttributeData attribute,
        string name)
    {
        foreach (var argument in attribute.NamedArguments)
        {
            if (argument.Key == name)
            {
                return argument.Value;
            }
        }

        return null;
    }

    /// <summary>
    ///     Returns whether a <c>[JsonConverter]</c>, or an attribute that derives from it, is on a symbol.
    /// </summary>
    /// <remarks>
    ///     A derived attribute counts, because System.Text.Json and the reader look for any <c>JsonConverterAttribute</c>.
    /// </remarks>
    public bool HasConverter(ISymbol symbol)
    {
        foreach (var attribute in symbol.GetAttributes())
        {
            if (IsOrDerives(attribute, JsonConverterAttribute))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    ///     Returns whether an argument of an attribute doesn't compile, which the compiler reports already.
    /// </summary>
    public static bool HasError(AttributeData attribute)
    {
        foreach (var argument in attribute.ConstructorArguments)
        {
            if (argument.Kind == TypedConstantKind.Error)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    ///     Returns whether an attribute is of a known attribute class.
    /// </summary>
    public static bool Is(
        AttributeData attribute,
        INamedTypeSymbol? attributeClass)
    {
        return attributeClass is not null && SymbolEqualityComparer.Default.Equals(attribute.AttributeClass, attributeClass);
    }

    /// <summary>
    ///     Returns whether a derived property inherits the attributes of a class, as <c>Inherited</c> of its
    ///     <c>[AttributeUsage]</c> states. <paramref name="allowsMultiple"/> is <c>AllowMultiple</c> of the same usage.
    /// </summary>
    public bool IsInherited(
        INamedTypeSymbol attributeClass,
        out bool allowsMultiple)
    {
        // AttributeUsageAttribute is inherited, so a class without one uses the one of its base class.
        for (var current = attributeClass; current is not null; current = current.BaseType)
        {
            if (Find(current, AttributeUsageAttribute) is not { } usage)
            {
                continue;
            }

            allowsMultiple = FindNamed(usage, "AllowMultiple")?.Value is true;
            return FindNamed(usage, "Inherited")?.Value is not false;
        }

        allowsMultiple = false;
        return true;
    }

    /// <summary>
    ///     Returns whether an attribute is of a known attribute class or of a class that derives from it.
    /// </summary>
    /// <remarks>
    ///     A derived class counts, because the reader finds an attribute with <c>Attribute.GetCustomAttributes</c>, which
    ///     returns the derived classes of the class it looks for.
    /// </remarks>
    public static bool IsOrDerives(
        AttributeData attribute,
        INamedTypeSymbol? attributeClass)
    {
        return IsOrDerives(attribute.AttributeClass, attributeClass);
    }

    /// <summary>
    ///     Returns whether a type is a known class or derives from it.
    /// </summary>
    public static bool IsOrDerives(
        ITypeSymbol? type,
        INamedTypeSymbol? baseClass)
    {
        for (var current = type; current is not null && baseClass is not null; current = current.BaseType)
        {
            if (SymbolEqualityComparer.Default.Equals(current, baseClass))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    ///     Returns whether a type is the given known type.
    /// </summary>
    public static bool IsType(
        ITypeSymbol type,
        INamedTypeSymbol? known)
    {
        return known is not null && SymbolEqualityComparer.Default.Equals(type, known);
    }

    /// <summary>
    ///     Returns whether a <c>[JsonObjectCreationHandling]</c> on a symbol sets <c>Populate</c>, or
    ///     <see langword="null"/> when the symbol doesn't have one.
    /// </summary>
    public bool? SetsPopulate(ISymbol symbol)
    {
        return Find(symbol, JsonObjectCreationHandlingAttribute) is { ConstructorArguments: [var handling] } ? handling.Value is Populate : null;
    }
}
