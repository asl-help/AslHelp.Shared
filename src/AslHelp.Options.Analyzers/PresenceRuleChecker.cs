using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using System.Collections.Immutable;

namespace AslHelp.Options.Analyzers;

/// <summary>
///     Reports <c>ASLOPT008</c> for <c>[RequiredWhen]</c> and <c>ASLOPT009</c> for <c>[RequiredAnyOf]</c>.
/// </summary>
internal static class PresenceRuleChecker
{
    public static void Check(
        SymbolAnalysisContext context,
        KnownSymbols symbols,
        MarkedType markedType)
    {
        foreach (var member in markedType.OwnMembers)
        {
            foreach (var attribute in member.Attributes)
            {
                if (KnownSymbols.Is(attribute, symbols.RequiredWhenAttribute))
                {
                    CheckRequiredWhen(context, symbols, markedType, member, attribute);
                    break;
                }
            }
        }

        for (var declaring = markedType.Symbol; declaring is { SpecialType: not SpecialType.System_Object }; declaring = declaring.BaseType)
        {
            // Stops at a marked base type, because the base type reports its own `[RequiredAnyOf]`.
            if (!SymbolEqualityComparer.Default.Equals(declaring, markedType.Symbol)
                && KnownSymbols.Find(declaring, symbols.OptionsAttribute) is not null)
            {
                break;
            }

            foreach (var attribute in declaring.GetAttributes())
            {
                if (KnownSymbols.Is(attribute, symbols.RequiredAnyOfAttribute))
                {
                    var location = SourceLocation.Of(attribute, markedType.Location, context.Compilation, context.CancellationToken);
                    CheckRequiredAnyOf(context, markedType.Symbol, attribute, location);
                }
            }
        }
    }

    private static void CheckRequiredAnyOf(
        SymbolAnalysisContext context,
        INamedTypeSymbol optionsType,
        AttributeData attribute,
        Location location)
    {
        if (attribute.ConstructorArguments is not [{ Kind: TypedConstantKind.Array } names])
        {
            return;
        }

        // Reports `[RequiredAnyOf(null)]` too, because the attribute reads a `null` array as no members.
        if (names.IsNull || names.Values.Length == 0)
        {
            context.ReportDiagnostic(Diagnostic.Create(OptionsDescriptors.RequiredAnyOfWithoutMembers, location));
            return;
        }

        foreach (var name in names.Values)
        {
            if (name.Value is string memberName && !Declares(optionsType, memberName))
            {
                context.ReportDiagnostic(Diagnostic.Create(OptionsDescriptors.RequiredAnyOfUnknownMember, location, memberName));
            }
        }
    }

    private static void CheckRequiredWhen(
        SymbolAnalysisContext context,
        KnownSymbols symbols,
        MarkedType markedType,
        OptionMember member,
        AttributeData attribute)
    {
        if (attribute.ConstructorArguments is not [{ Value: string option }, var values])
        {
            return;
        }

        var location = member.LocationOf(attribute, context.Compilation, context.CancellationToken);

        if (option == member.Name)
        {
            context.ReportDiagnostic(Diagnostic.Create(OptionsDescriptors.RequiredWhenSelf, location));
            return;
        }

        var decider = Find(markedType.Members, option);

        if (decider is null)
        {
            if (!Declares(markedType.Symbol, option))
            {
                context.ReportDiagnostic(Diagnostic.Create(OptionsDescriptors.RequiredWhenUnknownMember, location, option));
            }

            return;
        }

        var deciderType = decider.Type;
        var kind = decider.IsConverted ? ShapeKind.ConvertedLeaf : TypeShape.KindOf(deciderType, symbols);

        if (kind is ShapeKind.Unknown or ShapeKind.Unsupported)
        {
            return;
        }

        bool isNonFlagsEnum = kind == ShapeKind.Choice && KnownSymbols.Find(deciderType, symbols.FlagsAttribute) is null;

        if (!isNonFlagsEnum && kind is not (ShapeKind.String or ShapeKind.Bool))
        {
            context.ReportDiagnostic(Diagnostic.Create(OptionsDescriptors.RequiredWhenSiblingType, location, option));
            return;
        }

        if (values.IsNull || values.Kind != TypedConstantKind.Array || values.Values.Length == 0)
        {
            context.ReportDiagnostic(Diagnostic.Create(OptionsDescriptors.RequiredWhenNoValues, location));
            return;
        }

        // Leaves out a constructor parameter, because it has a default or `RespectRequiredConstructorParameters` can make it required.
        if (!markedType.IsCreatedEmpty && decider.Parameter is null && !decider.IsRequired(symbols))
        {
            context.ReportDiagnostic(Diagnostic.Create(OptionsDescriptors.RequiredWhenDefaultUnknown, location, option));
        }

        foreach (var value in values.Values)
        {
            // Skips a value that doesn't compile, because the compiler already reports it.
            if (value.Kind == TypedConstantKind.Error)
            {
                continue;
            }

            // Checks for an array first, because `Value` throws for it. An array that doesn't convert to `object[]` is passed as 1 value.
            bool hasType = value.Kind != TypedConstantKind.Array && kind switch
            {
                ShapeKind.Choice => value.Kind == TypedConstantKind.Enum && SymbolEqualityComparer.Default.Equals(value.Type, deciderType),
                ShapeKind.Bool => value.Value is bool,
                _ => value.Value is string,
            };

            if (!hasType)
            {
                context.ReportDiagnostic(Diagnostic.Create(
                    OptionsDescriptors.RequiredWhenValueType,
                    location,
                    TypeShape.DisplayValue(value),
                    option));
            }
            else if (kind == ShapeKind.Choice && !IsNamed((INamedTypeSymbol)deciderType, value.Value, decider, symbols))
            {
                context.ReportDiagnostic(Diagnostic.Create(
                    OptionsDescriptors.RequiredWhenValueNotMember,
                    location,
                    TypeShape.DisplayValue(value),
                    TypeShape.Display(deciderType)));
            }
        }
    }

    // Takes any instance property or field, because the settings can make more members options, such as with `IncludeFields`.
    private static bool Declares(
        INamedTypeSymbol type,
        string name)
    {
        for (var declaring = type; declaring is not null; declaring = declaring.BaseType)
        {
            foreach (var member in declaring.GetMembers(name))
            {
                if (!member.IsStatic && member is IPropertySymbol or IFieldSymbol)
                {
                    return true;
                }
            }
        }

        return false;
    }

    private static OptionMember? Find(
        ImmutableArray<OptionMember> members,
        string name)
    {
        foreach (var member in members)
        {
            if (member.Name == name)
            {
                return member;
            }
        }

        return null;
    }

    private static bool HasAliasFor(
        ImmutableArray<AttributeData> attributes,
        INamedTypeSymbol enumType,
        object? value,
        KnownSymbols symbols)
    {
        foreach (var attribute in attributes)
        {
            if (KnownSymbols.Is(attribute, symbols.ChoiceAliasAttribute)
                && attribute.ConstructorArguments is [{ Kind: TypedConstantKind.Enum } target, _]
                && SymbolEqualityComparer.Default.Equals(target.Type, enumType)
                && Equals(target.Value, value))
            {
                return true;
            }
        }

        return false;
    }

    // Looks at the aliases too, because an alias can stand for a value that no member has.
    private static bool IsNamed(
        INamedTypeSymbol enumType,
        object? value,
        OptionMember decider,
        KnownSymbols symbols)
    {
        foreach (var field in enumType.GetMembers())
        {
            if (field is not IFieldSymbol { IsConst: true } constant)
            {
                continue;
            }

            if (Equals(constant.ConstantValue, value) || HasAliasFor(constant.GetAttributes(), enumType, value, symbols))
            {
                return true;
            }
        }

        return HasAliasFor(decider.Attributes, enumType, value, symbols);
    }
}
