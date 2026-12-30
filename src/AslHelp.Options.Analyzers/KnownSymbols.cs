using Microsoft.CodeAnalysis;

namespace AslHelp.Options.Analyzers;

/// <summary>
///     Represents the known types of a compilation, with <see langword="null"/> for a missing type.
/// </summary>
internal sealed class KnownSymbols(
    Compilation compilation,
    INamedTypeSymbol optionsAttribute)
{
    // `JsonObjectCreationHandling.Populate` is 1.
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
    ///     Returns the value of a named argument, or <see langword="null"/> when the attribute doesn't set it.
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
    ///     Determines whether a constructor argument doesn't compile, which the compiler already reports.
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

    public static bool Is(
        AttributeData attribute,
        INamedTypeSymbol? attributeClass)
    {
        return attributeClass is not null && SymbolEqualityComparer.Default.Equals(attribute.AttributeClass, attributeClass);
    }

    /// <summary>
    ///     Determines whether a property that overrides another inherits attributes of the specified class.
    /// </summary>
    public bool IsInherited(
        INamedTypeSymbol attributeClass,
        out bool allowsMultiple)
    {
        // Looks at the base classes too, because `AttributeUsageAttribute` is itself inherited.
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

    public static bool IsOrDerives(
        AttributeData attribute,
        INamedTypeSymbol? attributeClass)
    {
        // Takes a derived class too, because the reader and System.Text.Json also find a derived attribute.
        return IsOrDerives(attribute.AttributeClass, attributeClass);
    }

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

    public static bool IsType(
        ITypeSymbol type,
        INamedTypeSymbol? known)
    {
        return known is not null && SymbolEqualityComparer.Default.Equals(type, known);
    }

    /// <summary>
    ///     Determines whether a <c>[JsonObjectCreationHandling]</c> on a symbol sets <c>Populate</c>, or returns
    ///     <see langword="null"/> when the symbol doesn't have the attribute.
    /// </summary>
    public bool? SetsPopulate(ISymbol symbol)
    {
        return Find(symbol, JsonObjectCreationHandlingAttribute) is { ConstructorArguments: [var handling] } ? handling.Value is Populate : null;
    }
}
