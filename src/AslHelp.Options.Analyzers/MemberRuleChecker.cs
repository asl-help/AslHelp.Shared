using AslHelp.Options.Contracts;
using AslHelp.Options.Numbers;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using System;
using System.Text.RegularExpressions;

namespace AslHelp.Options.Analyzers;

/// <summary>
///     Reports the validation attributes and the key of an option that the reader throws for, as <c>MemberRules</c> and
///     <c>ContractBuilder.CreateMember</c> of the reader check them.
/// </summary>
internal static class MemberRuleChecker
{
    /// <summary>
    ///     Reports <c>ASLOPT001</c> to <c>ASLOPT005</c> for 1 option.
    /// </summary>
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

                // MaxLength without an argument has the length -1, which means the largest length allowed.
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

                // Adds the lengths of a string member to the counts, because both apply to the member's own value.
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

    // Returns whether the rule fits. A kind that the declarations don't show counts as fitting, because only a read
    // shows whether the rule fits. A type that the reader doesn't read counts too, because the reader throws for the
    // type first. The message comes from the kind of the member's own value, as MemberRules.ThrowIfNotFitting picks it.
    private static bool CheckFit(
        SymbolAnalysisContext context,
        Location location,
        string attributeName,
        bool fits,
        ShapeKind kind,
        ShapeKind ownKind,
        ITypeSymbol type)
    {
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

    // Returns whether the lengths are valid.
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

    // Checks a pattern in the order the reader does: empty, then a construct that JavaScript reads differently, then
    // a pattern that the regular expressions of .NET can't parse. The message leaves out the parse error, because its
    // text depends on the runtime that hosts the compiler.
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
            context.ReportDiagnostic(Diagnostic.Create(OptionsDescriptors.PatternInvalid, location, pattern));
        }
    }

    private static void CheckRange(
        SymbolAnalysisContext context,
        Location location,
        AttributeData attribute)
    {
        // Range(int, int) and Range(double, double) pass the bounds first, Range(Type, string, string) after the type.
        var arguments = attribute.ConstructorArguments;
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
