using Microsoft.CodeAnalysis;
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Threading;

namespace AslHelp.Options.Analyzers;

/// <summary>
///     A type marked <c>[Options]</c> and its options.
/// </summary>
/// <param name="Symbol">The marked type.</param>
/// <param name="Location">The name of the marked type in its first declaration.</param>
/// <param name="Members">
///     Every option of the type and of its base types, the most derived declaration first, in the order System.Text.Json
///     lists them.
/// </param>
/// <param name="OwnMembers">
///     The options that this type reports, which leave out the options of a marked base type, because that base type
///     reports them.
/// </param>
/// <param name="IsCreatedEmpty">
///     Whether System.Text.Json creates the type without arguments, so the reader reads the defaults from a new instance.
/// </param>
internal sealed record MarkedType(
    INamedTypeSymbol Symbol,
    Location Location,
    ImmutableArray<OptionMember> Members,
    ImmutableArray<OptionMember> OwnMembers,
    bool IsCreatedEmpty)
{
    /// <summary>
    ///     Returns a marked type with the options that System.Text.Json reads and the reader keeps.
    /// </summary>
    /// <remarks>
    ///     A member counts when System.Text.Json reads it: a public instance property, or a property or field with
    ///     <c>[JsonInclude]</c>, without <c>[JsonIgnore]</c> or <c>[JsonExtensionData]</c>. A field only counts with
    ///     <c>[JsonInclude]</c>, because <c>IncludeFields</c> belongs to the settings. The reader keeps a member when the
    ///     document can set it through a setter or a constructor parameter, or fill the object its getter returns.
    /// </remarks>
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

                // Only the most derived declaration of a name counts, as for a member that a derived type overrides or
                // hides. A member that System.Text.Json doesn't list doesn't hide a base member, but an ignored one does.
                if (!IsListed(member, symbols) || !seen.Add(member.Name) || IsIgnored(member, symbols))
                {
                    continue;
                }

                var memberType = member is IPropertySymbol property ? property.Type : ((IFieldSymbol)member).Type;
                var parameter = FindParameter(constructor, member.Name, memberType);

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

                if (!isOfMarkedBase)
                {
                    ownMembers.Add(option);
                }
            }
        }

        return new(type, location, members.ToImmutable(), ownMembers.ToImmutable(), isCreatedEmpty);
    }

    // Adds the attributes of the overridden properties the way Attribute.GetCustomAttributes reads them: an attribute
    // class with Inherited counts, unless it doesn't allow multiple and a more derived property declares one.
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

    // Returns the constructor that System.Text.Json passes values to: the constructor with [JsonConstructor], or else
    // the only public constructor of a class without a public parameterless one. A struct without [JsonConstructor]
    // starts from its default value, as in JsonTypeInfo of System.Text.Json. A type is created empty when
    // JsonTypeInfo.CreateObject isn't null.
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

    // Returns whether the document can fill a list, dictionary or section that System.Text.Json creates without
    // arguments, as JsonTypeInfo.CreateObject needs. A collection interface of the BCL counts, because System.Text.Json
    // creates a List<T>, HashSet<T> or Dictionary<TKey, TValue> for it. An array can't take items. A struct would be
    // filled as a copy.
    private static bool IsFillable(
        ITypeSymbol type,
        KnownSymbols symbols)
    {
        if (type is not INamedTypeSymbol { TypeKind: TypeKind.Class or TypeKind.Interface } named)
        {
            return false;
        }

        var kind = TypeShape.KindOf(named, symbols);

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

    // [JsonIgnore] without a condition always ignores the member. A read skips it under JsonIgnoreCondition.Always,
    // which is 1, and JsonIgnoreCondition.WhenReading, which is 5.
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

        return KnownSymbols.FindNamed(ignore, "Condition") is not { } condition || condition.Value is 1 or 5;
    }

    private static bool IsListed(
        ISymbol member,
        KnownSymbols symbols)
    {
        return KnownSymbols.Find(member, symbols.JsonIncludeAttribute) is not null
            || (member is IPropertySymbol property
                && (property.GetMethod?.DeclaredAccessibility == Accessibility.Public
                    || property.SetMethod?.DeclaredAccessibility == Accessibility.Public));
    }

    // Returns whether the document fills the object that the getter of a member returns. Populate or Replace on the
    // member is used when it's there. Otherwise the reader populates a member that System.Text.Json can fill in a type
    // it creates empty, as OptionsReaderSettings.ResolvePopulatedMembers does.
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
///     1 option of a marked type: a property or field that System.Text.Json reads and the reader keeps as an option.
/// </summary>
/// <param name="Symbol">The property or field.</param>
/// <param name="Type">The declared type of the option without <see cref="Nullable{T}"/>, which the reader builds a contract for.</param>
/// <param name="IsConverted">Whether a <c>[JsonConverter]</c> on the member reads its whole value.</param>
/// <param name="Parameter">The constructor parameter that the option binds through, or <see langword="null"/>.</param>
/// <param name="Attributes">
///     The attributes of the member, of the members it overrides and of the constructor parameter it binds through, as
///     the reader reads them.
/// </param>
/// <param name="Location">The location of the member name, or of the marked type when the member is outside the compilation.</param>
internal sealed record OptionMember(
    ISymbol Symbol,
    ITypeSymbol Type,
    bool IsConverted,
    IParameterSymbol? Parameter,
    ImmutableArray<AttributeData> Attributes,
    Location Location)
{
    /// <summary>
    ///     The C# name of the member.
    /// </summary>
    public string Name => Symbol.Name;

    /// <summary>
    ///     Returns whether the member is <c>required</c> or marked <c>[JsonRequired]</c>, which System.Text.Json reads as
    ///     a required property.
    /// </summary>
    public bool IsRequired(KnownSymbols symbols)
    {
        return Symbol is IPropertySymbol { IsRequired: true } or IFieldSymbol { IsRequired: true }
            || KnownSymbols.Find(Symbol, symbols.JsonRequiredAttribute) is not null;
    }

    /// <summary>
    ///     Returns the location of an attribute of the member, or the member when the attribute is outside the compilation.
    /// </summary>
    public Location LocationOf(
        AttributeData attribute,
        Compilation compilation,
        CancellationToken cancellationToken)
    {
        return SourceLocation.Of(attribute, Location, compilation, cancellationToken);
    }
}
