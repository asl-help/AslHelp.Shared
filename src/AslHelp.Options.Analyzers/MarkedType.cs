using Microsoft.CodeAnalysis;
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Threading;

namespace AslHelp.Options.Analyzers;

/// <summary>
///     Represents a type marked <c>[Options]</c>.
/// </summary>
internal sealed record MarkedType(
    INamedTypeSymbol Symbol,
    Location Location,
    ImmutableArray<OptionMember> Members,
    ImmutableArray<OptionMember> OwnMembers,
    bool IsCreatedEmpty)
{
    public static MarkedType Create(
        INamedTypeSymbol type,
        Compilation compilation,
        KnownSymbols symbols)
    {
        var location = type.Locations[0];
        var constructor = FindConstructor(type, symbols, out bool isCreatedEmpty);
        var members = ImmutableArray.CreateBuilder<OptionMember>();
        var ownMembers = ImmutableArray.CreateBuilder<OptionMember>();
        HashSet<string> seen = [];
        bool isOfMarkedBase = false;

        for (var declaring = type; declaring is { SpecialType: not SpecialType.System_Object }; declaring = declaring.BaseType)
        {
            isOfMarkedBase |= !SymbolEqualityComparer.Default.Equals(declaring, type)
                && KnownSymbols.Find(declaring, symbols.OptionsAttribute) is not null;

            foreach (var member in declaring.GetMembers())
            {
                if (member.IsStatic || member.IsImplicitlyDeclared || member is not (IPropertySymbol { IsIndexer: false } or IFieldSymbol))
                {
                    continue;
                }

                // Checks `IsIgnored` last, because an ignored member hides a base member of the same name but an unlisted member doesn't.
                if (!IsListed(member, symbols) || !seen.Add(member.Name) || IsIgnored(member, symbols))
                {
                    continue;
                }

                var memberType = member is IPropertySymbol property ? property.Type : ((IFieldSymbol)member).Type;
                var parameter = FindParameter(constructor, member.Name, memberType);

                // Skips a member that the document can't set or fill, because it isn't an option.
                if (parameter is null && !IsSettable(member, symbols) && !IsPopulated(member, memberType, isCreatedEmpty, symbols))
                {
                    continue;
                }

                OptionMember option = new(
                    member,
                    TypeShape.Unwrap(memberType),
                    symbols.HasConverter(member),
                    parameter,
                    CollectAttributes(member, parameter, symbols),
                    SourceLocation.Of(member, location, compilation));

                members.Add(option);

                // Leaves out the options of a marked base type, because the base type reports them itself.
                if (!isOfMarkedBase)
                {
                    ownMembers.Add(option);
                }
            }
        }

        return new(type, location, members.ToImmutable(), ownMembers.ToImmutable(), isCreatedEmpty);
    }

    // Adds the attributes of overridden properties, because Roslyn doesn't return inherited attributes but the reader finds them.
    private static ImmutableArray<AttributeData> CollectAttributes(
        ISymbol member,
        IParameterSymbol? parameter,
        KnownSymbols symbols)
    {
        var attributes = member.GetAttributes();

        if (member is IPropertySymbol { OverriddenProperty: not null } property)
        {
            var builder = attributes.ToBuilder();

            for (var overridden = property.OverriddenProperty; overridden is not null; overridden = overridden.OverriddenProperty)
            {
                foreach (var attribute in overridden.GetAttributes())
                {
                    if (attribute.AttributeClass is not { } attributeClass || !symbols.IsInherited(attributeClass, out bool allowsMultiple))
                    {
                        continue;
                    }

                    // Keeps only the most derived attribute of a class without `AllowMultiple`, as `Attribute.GetCustomAttributes` does.
                    if (allowsMultiple || !builder.Any(declared => SymbolEqualityComparer.Default.Equals(declared.AttributeClass, attributeClass)))
                    {
                        builder.Add(attribute);
                    }
                }
            }

            attributes = builder.ToImmutable();
        }

        return parameter is null ? attributes : attributes.AddRange(parameter.GetAttributes());
    }

    // Finds the constructor that System.Text.Json passes values to. `isCreatedEmpty` is `true` when `JsonTypeInfo.CreateObject` isn't `null`.
    private static IMethodSymbol? FindConstructor(
        INamedTypeSymbol type,
        KnownSymbols symbols,
        out bool isCreatedEmpty)
    {
        IMethodSymbol? single = null;
        int publicCount = 0;
        bool hasParameterless = false;

        foreach (var constructor in type.InstanceConstructors)
        {
            if (KnownSymbols.Find(constructor, symbols.JsonConstructorAttribute) is not null)
            {
                isCreatedEmpty = constructor.Parameters.Length == 0 && !type.IsAbstract;
                return constructor;
            }

            if (constructor.DeclaredAccessibility == Accessibility.Public)
            {
                single = constructor;
                publicCount++;
                hasParameterless |= constructor.Parameters.Length == 0;
            }
        }

        // Ignores the constructors of a struct, because System.Text.Json only uses them with `[JsonConstructor]`.
        isCreatedEmpty = type.IsValueType || (hasParameterless && !type.IsAbstract);
        return type.IsValueType || hasParameterless || publicCount != 1 ? null : single;
    }

    private static IParameterSymbol? FindParameter(
        IMethodSymbol? constructor,
        string memberName,
        ITypeSymbol memberType)
    {
        if (constructor is null)
        {
            return null;
        }

        foreach (var parameter in constructor.Parameters)
        {
            if (string.Equals(parameter.Name, memberName, StringComparison.OrdinalIgnoreCase)
                && SymbolEqualityComparer.Default.Equals(parameter.Type, memberType))
            {
                return parameter;
            }
        }

        return null;
    }

    private static bool IsFillable(
        ITypeSymbol type,
        KnownSymbols symbols)
    {
        // Leaves out an array, because it can't take items, and a struct, because System.Text.Json would fill a copy.
        if (type is not INamedTypeSymbol { TypeKind: TypeKind.Class or TypeKind.Interface } named)
        {
            return false;
        }

        var kind = TypeShape.KindOf(named, symbols);

        // Takes a collection interface of the BCL, because System.Text.Json creates a collection for it, such as a `List<T>`.
        if (named.TypeKind == TypeKind.Interface)
        {
            return kind is ShapeKind.List or ShapeKind.Dictionary
                && named.ContainingNamespace is { Name: "Generic" or "Collections" } containing
                && containing.ToDisplayString() is "System.Collections" or "System.Collections.Generic"
                && !KnownSymbols.IsType(named.OriginalDefinition, symbols.AsyncEnumerable);
        }

        if (kind is not (ShapeKind.List or ShapeKind.Dictionary or ShapeKind.Object))
        {
            return false;
        }

        _ = FindConstructor(named, symbols, out bool isCreatedEmpty);
        return isCreatedEmpty;
    }

    private static bool IsIgnored(
        ISymbol member,
        KnownSymbols symbols)
    {
        if (KnownSymbols.Find(member, symbols.JsonExtensionDataAttribute) is not null)
        {
            return true;
        }

        if (KnownSymbols.Find(member, symbols.JsonIgnoreAttribute) is not { } ignore)
        {
            return false;
        }

        // A `[JsonIgnore]` without a condition means `JsonIgnoreCondition.Always`, which is 1. `JsonIgnoreCondition.WhenReading` is 5.
        return KnownSymbols.FindNamed(ignore, "Condition") is not { } condition || condition.Value is 1 or 5;
    }

    private static bool IsListed(
        ISymbol member,
        KnownSymbols symbols)
    {
        // Lists a field only with `[JsonInclude]`, because `IncludeFields` is a setting that the analyzer can't read.
        return KnownSymbols.Find(member, symbols.JsonIncludeAttribute) is not null
            || (member is IPropertySymbol property
                && (property.GetMethod?.DeclaredAccessibility == Accessibility.Public
                    || property.SetMethod?.DeclaredAccessibility == Accessibility.Public));
    }

    // Counts a fillable member without `[JsonObjectCreationHandling]` as populated, as `OptionsReaderSettings.ResolvePopulatedMembers` does.
    private static bool IsPopulated(
        ISymbol member,
        ITypeSymbol memberType,
        bool isCreatedEmpty,
        KnownSymbols symbols)
    {
        return symbols.SetsPopulate(member) ?? (isCreatedEmpty && IsFillable(memberType, symbols));
    }

    private static bool IsSettable(
        ISymbol member,
        KnownSymbols symbols)
    {
        return member switch
        {
            IPropertySymbol { SetMethod: { } setter } => setter.DeclaredAccessibility == Accessibility.Public
                || KnownSymbols.Find(member, symbols.JsonIncludeAttribute) is not null,
            IFieldSymbol field => !field.IsReadOnly && !field.IsConst,
            _ => false,
        };
    }
}

/// <summary>
///     Represents a property or field that the reader keeps as an option.
/// </summary>
internal sealed record OptionMember(
    ISymbol Symbol,
    ITypeSymbol Type,
    bool IsConverted,
    IParameterSymbol? Parameter,
    ImmutableArray<AttributeData> Attributes,
    Location Location)
{
    public string Name => Symbol.Name;

    public bool IsRequired(KnownSymbols symbols)
    {
        return Symbol is IPropertySymbol { IsRequired: true } or IFieldSymbol { IsRequired: true }
            || KnownSymbols.Find(Symbol, symbols.JsonRequiredAttribute) is not null;
    }

    /// <summary>
    ///     Returns the location of an attribute, or <c>Location</c> for an attribute outside the compilation.
    /// </summary>
    public Location LocationOf(
        AttributeData attribute,
        Compilation compilation,
        CancellationToken cancellationToken)
    {
        return SourceLocation.Of(attribute, Location, compilation, cancellationToken);
    }
}
