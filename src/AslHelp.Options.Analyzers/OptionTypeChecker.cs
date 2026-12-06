using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using System;

namespace AslHelp.Options.Analyzers;

/// <summary>
///     Reports the types that the reader throws for, as <c>ContractBuilder.CreateComposite</c>,
///     <c>ContractBuilder.CreateDictionary</c> and <c>ContractBuilder.ThrowIfNumberHandlingIsLoose</c> of the reader
///     check them.
/// </summary>
/// <remarks>
///     The check runs on the marked type, on the type of each option and on the items and values those types reach. The
///     options of a section are only checked when the section is marked too.
/// </remarks>
internal static class OptionTypeChecker
{
    /// <summary>
    ///     Reports <c>ASLOPT010</c> for a marked type and its options.
    /// </summary>
    public static void Check(
        SymbolAnalysisContext context,
        KnownSymbols symbols,
        MarkedType markedType)
    {
        CheckType(context, symbols, markedType.Symbol, markedType.Location);

        foreach (var member in markedType.OwnMembers)
        {
            // Checks the number handling before the converter, because the reader checks it for every option.
            if (KnownSymbols.Find(member.Symbol, symbols.JsonNumberHandlingAttribute) is { } handling && IsLoose(handling))
            {
                var location = member.LocationOf(handling, context.Compilation, context.CancellationToken);
                context.ReportDiagnostic(Diagnostic.Create(OptionsDescriptors.NumberHandling, location));
            }

            // System.Text.Json throws for Populate on an array, because an array can't take the items of a document.
            if (member.Type is IArrayTypeSymbol && symbols.SetsPopulate(member.Symbol) == true)
            {
                context.ReportDiagnostic(Diagnostic.Create(OptionsDescriptors.PopulatedArray, member.Location));
            }

            // A converter on the member reads its whole value, so its type doesn't need to be an options type.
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
        // An integer, string or enum key has a reader of its own. System.Text.Json reads a key under a converter with that converter.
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

    // Checks the type, each list and dictionary it reaches through items and values, and the type they end at.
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

    // JsonNumberHandling.Strict is 0.
    private static bool IsLoose(AttributeData handling)
    {
        return handling.ConstructorArguments is [{ Kind: not TypedConstantKind.Error, Value: not 0 }];
    }

    // Reports a tuple, a polymorphic type or loose number handling on a list, dictionary or object. Returns whether it
    // reported one, because the reader stops at the first.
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

    // A tuple has fields, which System.Text.Json doesn't read, so it would be an object without options.
    private static bool IsTuple(ITypeSymbol type)
    {
        return type is INamedTypeSymbol { IsGenericType: true } named
            && named.ContainingNamespace is { Name: "System", ContainingNamespace.IsGlobalNamespace: true }
            && (named.MetadataName.StartsWith("ValueTuple`", StringComparison.Ordinal)
                || named.MetadataName.StartsWith("Tuple`", StringComparison.Ordinal));
    }
}
