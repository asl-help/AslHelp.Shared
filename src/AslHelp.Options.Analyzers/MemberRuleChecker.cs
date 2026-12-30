using AslHelp.Options.Contracts;
using AslHelp.Options.Numbers;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using System;
using System.Text.RegularExpressions;

namespace AslHelp.Options.Analyzers;

/// <summary>
///     Reports <c>ASLOPT001</c> to <c>ASLOPT005</c> for the validation attributes and the key of an option.
/// </summary>
internal static class MemberRuleChecker
{
    public static void Check(
        SymbolAnalysisContext context,
        KnownSymbols symbols,
        OptionMember member)
    {
        CheckKey(context, symbols, member);

        var type = member.Type;
        var ownKind = member.IsConverted ? ShapeKind.ConvertedLeaf : TypeShape.KindOf(type, symbols);
        var innermostKind = member.IsConverted ? ShapeKind.ConvertedLeaf : TypeShape.FollowItems(type, symbols).EndKind;
        bool hasLength = ownKind is ShapeKind.String or ShapeKind.List or ShapeKind.Dictionary;
        bool isNumber = innermostKind is ShapeKind.Integer or ShapeKind.Float or ShapeKind.Decimal;
        int highestMinimum = 0;
        int lowestMaximum = int.MaxValue;
        int lengthRuleCount = 0;

        foreach (var attribute in member.Attributes)
        {
            if (KnownSymbols.HasError(attribute))
            {
                continue;
            }

            var location = member.LocationOf(attribute, context.Compilation, context.CancellationToken);

            if (KnownSymbols.IsOrDerives(attribute, symbols.MinLengthAttribute))
            {
                bool fits = CheckFit(context, location, "MinLength", hasLength, ownKind, ownKind, type);
                int length = attribute.ConstructorArguments is [{ Value: int value }] ? value : 0;

                if (KnownSymbols.Is(attribute, symbols.MinLengthAttribute)
                    && CheckLengths(context, location, "MinLength", length, int.MaxValue)
                    && fits)
                {
                    highestMinimum = Math.Max(highestMinimum, length);
                    lengthRuleCount++;
                }
            }
            else if (KnownSymbols.IsOrDerives(attribute, symbols.MaxLengthAttribute))
            {
                bool fits = CheckFit(context, location, "MaxLength", hasLength, ownKind, ownKind, type);

                // Treats -1 as no limit, because that is the length of a `MaxLength` without an argument.
                int length = attribute.ConstructorArguments is [{ Value: int value }] && value != -1 ? value : int.MaxValue;

                if (KnownSymbols.Is(attribute, symbols.MaxLengthAttribute) && CheckLengths(context, location, "MaxLength", 0, length) && fits)
                {
                    lowestMaximum = Math.Min(lowestMaximum, length);
                    lengthRuleCount++;
                }
            }
            else if (KnownSymbols.IsOrDerives(attribute, symbols.RangeAttribute))
            {
                _ = CheckFit(context, location, "Range", isNumber, innermostKind, ownKind, type);

                if (KnownSymbols.Is(attribute, symbols.RangeAttribute))
                {
                    CheckRange(context, location, attribute);
                }
            }
            else if (KnownSymbols.IsOrDerives(attribute, symbols.StringLengthAttribute))
            {
                bool fits = CheckFit(context, location, "StringLength", innermostKind == ShapeKind.String, innermostKind, ownKind, type);
                int maximum = attribute.ConstructorArguments is [{ Value: int value }] ? value : 0;
                int minimum = KnownSymbols.FindNamed(attribute, "MinimumLength")?.Value is int named ? named : 0;

                // Adds the lengths of a string, because they apply to the same value as the counts.
                if (KnownSymbols.Is(attribute, symbols.StringLengthAttribute)
                    && CheckLengths(context, location, "StringLength", minimum, maximum)
                    && fits
                    && ownKind == ShapeKind.String)
                {
                    highestMinimum = Math.Max(highestMinimum, minimum);
                    lowestMaximum = Math.Min(lowestMaximum, maximum);
                    lengthRuleCount++;
                }
            }
            else if (KnownSymbols.IsOrDerives(attribute, symbols.RegularExpressionAttribute))
            {
                _ = CheckFit(context, location, "RegularExpression", innermostKind == ShapeKind.String, innermostKind, ownKind, type);

                if (KnownSymbols.Is(attribute, symbols.RegularExpressionAttribute) && attribute.ConstructorArguments is [{ Value: string pattern }])
                {
                    CheckPattern(context, location, pattern);
                }
            }
        }

        if (lengthRuleCount > 1 && highestMinimum > lowestMaximum)
        {
            context.ReportDiagnostic(Diagnostic.Create(OptionsDescriptors.LengthsContradict, member.Location));
        }
    }

    private static bool CheckFit(
        SymbolAnalysisContext context,
        Location location,
        string attributeName,
        bool fits,
        ShapeKind kind,
        ShapeKind ownKind,
        ITypeSymbol type)
    {
        // Takes an unknown kind, because only a read shows it, and an unsupported type, because `OptionTypeChecker` reports it.
        if (fits || kind is ShapeKind.Unknown or ShapeKind.Unsupported)
        {
            return true;
        }

        var descriptor = ownKind == ShapeKind.ConvertedLeaf ? OptionsDescriptors.RuleOnConvertedType : OptionsDescriptors.RuleDoesNotFit;
        context.ReportDiagnostic(Diagnostic.Create(descriptor, location, attributeName, TypeShape.Display(type)));

        return false;
    }

    private static void CheckKey(
        SymbolAnalysisContext context,
        KnownSymbols symbols,
        OptionMember member)
    {
        if (KnownSymbols.Find(member.Symbol, symbols.JsonPropertyNameAttribute) is not { ConstructorArguments: [{ Value: string key }] } attribute)
        {
            return;
        }

        var location = member.LocationOf(attribute, context.Compilation, context.CancellationToken);

        if (key.Length == 0)
        {
            context.ReportDiagnostic(Diagnostic.Create(OptionsDescriptors.KeyEmpty, location));
        }
        else if (key.Contains(':', StringComparison.Ordinal))
        {
            context.ReportDiagnostic(Diagnostic.Create(OptionsDescriptors.KeyWithColon, location, key));
        }
    }

    private static bool CheckLengths(
        SymbolAnalysisContext context,
        Location location,
        string attributeName,
        int minimum,
        int maximum)
    {
        if (minimum >= 0 && maximum >= 0 && minimum <= maximum)
        {
            return true;
        }

        context.ReportDiagnostic(Diagnostic.Create(OptionsDescriptors.LengthsInvalid, location, attributeName));
        return false;
    }

    private static void CheckPattern(
        SymbolAnalysisContext context,
        Location location,
        string pattern)
    {
        if (pattern.Length == 0)
        {
            context.ReportDiagnostic(Diagnostic.Create(OptionsDescriptors.PatternEmpty, location));
            return;
        }

        // Runs before the parse, because the reader looks for this error first.
        if (JavaScriptPattern.FindDotNetOnly(pattern) is { } construct)
        {
            context.ReportDiagnostic(Diagnostic.Create(OptionsDescriptors.PatternDialect, location, pattern, construct));
            return;
        }

        try
        {
            _ = new Regex(pattern, RegexOptions.ECMAScript | RegexOptions.CultureInvariant);
        }
        catch (ArgumentException)
        {
            // Leaves out the parse error, because its text depends on the runtime that hosts the compiler.
            context.ReportDiagnostic(Diagnostic.Create(OptionsDescriptors.PatternInvalid, location, pattern));
        }
    }

    private static void CheckRange(
        SymbolAnalysisContext context,
        Location location,
        AttributeData attribute)
    {
        var arguments = attribute.ConstructorArguments;
        // Skips the first argument of `Range(Type, string, string)`, because the bounds come after the type.
        int first = arguments.Length == 3 ? 1 : 0;

        if (arguments.Length < 2)
        {
            return;
        }

        if (!RangeBound.TryCreate(arguments[first].Value, out var minimum) || !RangeBound.TryCreate(arguments[first + 1].Value, out var maximum))
        {
            context.ReportDiagnostic(Diagnostic.Create(OptionsDescriptors.RangeBoundsInvalid, location));
            return;
        }

        if (RangeBound.IsUpsideDown(minimum, maximum))
        {
            context.ReportDiagnostic(Diagnostic.Create(OptionsDescriptors.RangeMinimumAboveMaximum, location));
        }
    }
}
