using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using System;

namespace AslHelp.Options.Analyzers;

/// <summary>
///     Reports <c>ASLOPT010</c> for a marked type and its options.
/// </summary>
internal static class OptionTypeChecker
{
    public static void Check(
        SymbolAnalysisContext context,
        KnownSymbols symbols,
        MarkedType markedType)
    {
        CheckType(context, symbols, markedType.Symbol, markedType.Location);

        foreach (var member in markedType.OwnMembers)
        {
            // Runs before the check for a converter, because the reader checks the number handling of every option.
            if (KnownSymbols.Find(member.Symbol, symbols.JsonNumberHandlingAttribute) is { } handling && IsLoose(handling))
            {
                var location = member.LocationOf(handling, context.Compilation, context.CancellationToken);
                context.ReportDiagnostic(Diagnostic.Create(OptionsDescriptors.NumberHandling, location));
            }

            // Reports an array with `Populate`, because System.Text.Json throws for it.
            if (member.Type is IArrayTypeSymbol && symbols.SetsPopulate(member.Symbol) == true)
            {
                context.ReportDiagnostic(Diagnostic.Create(OptionsDescriptors.PopulatedArray, member.Location));
            }

            // Skips the type of a member with a converter, because the converter reads the whole value.
            if (member.IsConverted)
            {
                continue;
            }

            CheckType(context, symbols, member.Type, member.Location);
        }
    }

    private static void CheckDictionaryKey(
        SymbolAnalysisContext context,
        KnownSymbols symbols,
        ITypeSymbol keyType,
        Location location)
    {
        // Takes any key with a converter, because the analyzer doesn't check whether the converter can read a key.
        if (TypeShape.KindOf(keyType, symbols) is ShapeKind.Integer or ShapeKind.String or ShapeKind.Choice or ShapeKind.ConvertedLeaf)
        {
            return;
        }

        bool isRefused = keyType.SpecialType == SpecialType.System_Object
            || keyType is IArrayTypeSymbol
            || keyType.OriginalDefinition.SpecialType == SpecialType.System_Nullable_T;

        if (isRefused)
        {
            context.ReportDiagnostic(Diagnostic.Create(OptionsDescriptors.DictionaryKeyType, location, TypeShape.Display(keyType)));
        }
    }

    private static void CheckType(
        SymbolAnalysisContext context,
        KnownSymbols symbols,
        ITypeSymbol type,
        Location location)
    {
        var path = TypeShape.FollowItems(type, symbols);

        foreach (var level in path.Levels)
        {
            if (ReportsShape(context, symbols, level.Type, location))
            {
                return;
            }

            if (level.Key is not null)
            {
                CheckDictionaryKey(context, symbols, level.Key, location);
            }
        }

        switch (path.EndKind)
        {
            case ShapeKind.Unsupported:
            {
                context.ReportDiagnostic(Diagnostic.Create(OptionsDescriptors.UnsupportedType, location, TypeShape.Display(path.End!)));
                break;
            }
            case ShapeKind.Object:
            {
                var end = path.End!;

                if (!ReportsShape(context, symbols, end, location) && (end.TypeKind == TypeKind.Interface || end.IsAbstract))
                {
                    context.ReportDiagnostic(Diagnostic.Create(OptionsDescriptors.AbstractType, location, TypeShape.Display(end)));
                }

                break;
            }
        }
    }

    // `JsonNumberHandling.Strict` is 0.
    private static bool IsLoose(AttributeData handling)
    {
        return handling.ConstructorArguments is [{ Kind: not TypedConstantKind.Error, Value: not 0 }];
    }

    // Returns whether it reported an error, because the reader stops at the first error.
    private static bool ReportsShape(
        SymbolAnalysisContext context,
        KnownSymbols symbols,
        ITypeSymbol type,
        Location location)
    {
        string typeName = TypeShape.Display(type);

        if (IsTuple(type))
        {
            context.ReportDiagnostic(Diagnostic.Create(OptionsDescriptors.TupleType, location, typeName));
            return true;
        }

        if (KnownSymbols.Find(type, symbols.JsonPolymorphicAttribute) is not null
            || KnownSymbols.Find(type, symbols.JsonDerivedTypeAttribute) is not null)
        {
            context.ReportDiagnostic(Diagnostic.Create(OptionsDescriptors.PolymorphicType, location, typeName));
            return true;
        }

        if (KnownSymbols.Find(type, symbols.JsonNumberHandlingAttribute) is { } handling && IsLoose(handling))
        {
            context.ReportDiagnostic(Diagnostic.Create(OptionsDescriptors.NumberHandling, location));
            return true;
        }

        return false;
    }

    // A `ValueTuple` only has fields, which System.Text.Json doesn't read by default.
    private static bool IsTuple(ITypeSymbol type)
    {
        return type is INamedTypeSymbol { IsGenericType: true } named
            && named.ContainingNamespace is { Name: "System", ContainingNamespace.IsGlobalNamespace: true }
            && (named.MetadataName.StartsWith("ValueTuple`", StringComparison.Ordinal)
                || named.MetadataName.StartsWith("Tuple`", StringComparison.Ordinal));
    }
}
