using AslHelp.Options.Contracts;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Threading;

namespace AslHelp.Options.Analyzers;

/// <summary>
///     Represents the result of checking an enum, which the marked types of a compilation share.
/// </summary>
internal sealed record EnumCheck(
    Dictionary<string, string>? Names,
    ImmutableArray<EnumFault> Faults,
    bool IsInSource);

/// <summary>
///     Represents a diagnostic for an enum, without a location when the enum is outside the compilation.
/// </summary>
internal sealed record EnumFault(
    DiagnosticDescriptor Descriptor,
    Location? Location,
    object[] Arguments);

/// <summary>
///     Reports <c>ASLOPT006</c> and <c>ASLOPT007</c> for the aliases of an option and the enums it reaches.
/// </summary>
internal static class ChoiceChecker
{
    public static void Check(
        SymbolAnalysisContext context,
        KnownSymbols symbols,
        ConcurrentDictionary<INamedTypeSymbol, EnumCheck> enumChecks,
        MarkedType markedType)
    {
        Dictionary<INamedTypeSymbol, EnumCheck> ownChecks = [with(SymbolEqualityComparer.Default)];

        foreach (var member in markedType.OwnMembers)
        {
            // Skips the type of a member with a converter, because the converter reads the whole value.
            var path = member.IsConverted ? null : TypeShape.FollowItems(member.Type, symbols);
            var enums = path is null ? [] : Reached(path, symbols, stopsAtRecursion: false);

            foreach (var enumType in enums)
            {
                if (ownChecks.ContainsKey(enumType))
                {
                    continue;
                }

                var check = GetCheck(context, symbols, enumChecks, enumType, out bool isFirst);
                ownChecks.Add(enumType, check);

                // Reports an enum in the compilation only once, because its faults point at the enum and not at the option.
                if (isFirst || !check.IsInSource)
                {
                    foreach (var fault in check.Faults)
                    {
                        context.ReportDiagnostic(Diagnostic.Create(fault.Descriptor, fault.Location ?? member.Location, fault.Arguments));
                    }
                }
            }

            List<AttributeData> aliases =
            [
                .. member.Attributes.Where(attribute =>
                    KnownSymbols.Is(attribute, symbols.ChoiceAliasAttribute) && !KnownSymbols.HasError(attribute)),
            ];

            if (aliases.Count == 0)
            {
                continue;
            }

            // Stops at a recursive collection, because the reader doesn't pass aliases on to its keys and items.
            var targets = path is null ? [] : Reached(path, symbols, stopsAtRecursion: true);
            CheckOptionAliases(context, member, aliases, targets);

            foreach (var enumType in enums)
            {
                if (ownChecks[enumType].Names is { } names)
                {
                    CheckAliasClashes(context, member, aliases, enumType, names);
                }
            }
        }
    }

    // Returns the name that clashes, or `null` when the name was added.
    private static string? AddName(
        Dictionary<string, string> seen,
        string name)
    {
        if (seen.TryGetValue(name, out string? taken))
        {
            return taken;
        }

        seen.Add(name, name);
        return null;
    }

    private static void CheckAliasClashes(
        SymbolAnalysisContext context,
        OptionMember member,
        List<AttributeData> aliases,
        INamedTypeSymbol enumType,
        Dictionary<string, string> enumNames)
    {
        Dictionary<string, string> seen = new(enumNames, AsciiCaseComparer.Instance);

        foreach (var alias in aliases)
        {
            if (alias.ConstructorArguments is [var target, { Value: string text }]
                && IsValueOf(target, enumType)
                && !string.IsNullOrWhiteSpace(text)
                && AddName(seen, text) is { } taken)
            {
                var location = member.LocationOf(alias, context.Compilation, context.CancellationToken);
                context.ReportDiagnostic(Diagnostic.Create(OptionsDescriptors.ChoiceNameClash, location, text, taken));
            }
        }
    }

    private static EnumCheck CheckEnum(
        KnownSymbols symbols,
        INamedTypeSymbol enumType,
        Compilation compilation,
        CancellationToken cancellationToken)
    {
        var enumLocation = SourceLocation.Find(enumType, compilation);
        bool isInSource = enumLocation is not null;
        string enumName = TypeShape.Display(enumType);
        IFieldSymbol[] fields = [.. enumType.GetMembers().OfType<IFieldSymbol>().Where(static field => field.IsConst)];

        if (fields.Length == 0)
        {
            return new(null, [new(OptionsDescriptors.EnumWithoutMembers, enumLocation, [enumName])], isInSource);
        }

        Dictionary<string, string> seen = [with(AsciiCaseComparer.Instance)];
        var faults = ImmutableArray.CreateBuilder<EnumFault>();

        Location? locate(AttributeData? attribute, IFieldSymbol field)
        {
            if (!isInSource)
            {
                return null;
            }

            var attributeLocation = attribute is null ? null : SourceLocation.Find(attribute, compilation, cancellationToken);
            return attributeLocation ?? SourceLocation.Find(field, compilation);
        }

        void addName(string name, AttributeData? attribute, IFieldSymbol field)
        {
            if (AddName(seen, name) is { } taken)
            {
                faults.Add(new(OptionsDescriptors.ChoiceNameClash, locate(attribute, field), [name, taken]));
            }
        }

        foreach (var field in fields)
        {
            if (KnownSymbols.Find(field, symbols.JsonStringEnumMemberNameAttribute) is { ConstructorArguments: [{ Value: string name }] } attribute)
            {
                if (string.IsNullOrWhiteSpace(name))
                {
                    faults.Add(new(OptionsDescriptors.ChoiceNameEmpty, locate(attribute, field), [$"{enumName}.{field.Name}"]));
                }
                else
                {
                    addName(name, attribute, field);
                }
            }
            else if (DefaultName(field.Name) is { } defaultName)
            {
                addName(defaultName, null, field);
            }
        }

        // Adds the aliases after every name, because the reader does too and the message depends on the order.
        foreach (var field in fields)
        {
            foreach (var alias in field.GetAttributes())
            {
                if (!KnownSymbols.Is(alias, symbols.ChoiceAliasAttribute) || KnownSymbols.HasError(alias))
                {
                    continue;
                }

                // Only checks the value of `[ChoiceAlias(member, alias)]`, because every other alias stands for the member it's on.
                if (alias.ConstructorArguments is [{ IsNull: false } target, _] && !IsValueOf(target, enumType))
                {
                    faults.Add(new(OptionsDescriptors.AliasOfAnotherType, locate(alias, field), [TypeShape.DisplayValue(target), enumName]));
                }

                if (alias.ConstructorArguments is not [.., { Value: string text }] || string.IsNullOrWhiteSpace(text))
                {
                    faults.Add(new(OptionsDescriptors.AliasEmpty, locate(alias, field), []));
                }
                else
                {
                    addName(text, alias, field);
                }
            }
        }

        return new(seen, faults.ToImmutable(), isInSource);
    }

    private static void CheckOptionAliases(
        SymbolAnalysisContext context,
        OptionMember member,
        List<AttributeData> aliases,
        List<INamedTypeSymbol> enums)
    {
        foreach (var alias in aliases)
        {
            var location = member.LocationOf(alias, context.Compilation, context.CancellationToken);

            if (enums.Count == 0)
            {
                context.ReportDiagnostic(Diagnostic.Create(OptionsDescriptors.AliasOnNonChoice, location));
                continue;
            }

            // Matches `[ChoiceAlias(alias)]` and `[ChoiceAlias(null, alias)]`, which don't set the value that the alias stands for.
            if (alias.ConstructorArguments is [{ Kind: TypedConstantKind.Primitive }] or [{ IsNull: true }, _])
            {
                string text = alias.ConstructorArguments[^1].Value as string ?? "";
                context.ReportDiagnostic(Diagnostic.Create(OptionsDescriptors.AliasNeedsMember, location, text));
                continue;
            }

            if (alias.ConstructorArguments is not [var target, { Value: var aliasText }])
            {
                continue;
            }

            if (string.IsNullOrWhiteSpace(aliasText as string))
            {
                context.ReportDiagnostic(Diagnostic.Create(OptionsDescriptors.AliasEmpty, location));
            }

            foreach (var enumType in enums)
            {
                if (!IsValueOf(target, enumType))
                {
                    context.ReportDiagnostic(Diagnostic.Create(
                        OptionsDescriptors.AliasOfAnotherType,
                        location,
                        TypeShape.DisplayValue(target),
                        TypeShape.Display(enumType)));
                }
            }
        }
    }

    // Returns `null` for a name that a policy of System.Text.Json splits, because the policy is a setting that the analyzer can't read.
    private static string? DefaultName(string name)
    {
        for (int i = 0; i < name.Length; i++)
        {
            char current = name[i];

            if (current > '\x7F')
            {
                return null;
            }

            if (i > 0 && current is >= 'A' and <= 'Z')
            {
                char previous = name[i - 1];
                bool isAfterLower = previous is (>= 'a' and <= 'z') or (>= '0' and <= '9');
                bool isBeforeLower = previous is >= 'A' and <= 'Z' && i + 1 < name.Length && name[i + 1] is >= 'a' and <= 'z';

                if (isAfterLower || isBeforeLower)
                {
                    return null;
                }
            }
        }

#pragma warning disable CA1308
        return name.ToLowerInvariant();
#pragma warning restore CA1308
    }

    private static EnumCheck GetCheck(
        SymbolAnalysisContext context,
        KnownSymbols symbols,
        ConcurrentDictionary<INamedTypeSymbol, EnumCheck> enumChecks,
        INamedTypeSymbol enumType,
        out bool isFirst)
    {
        if (enumChecks.TryGetValue(enumType, out var check))
        {
            isFirst = false;
            return check;
        }

        check = CheckEnum(symbols, enumType, context.Compilation, context.CancellationToken);
        // Uses the result of `TryAdd`, because another thread can add a check for the enum first.
        isFirst = enumChecks.TryAdd(enumType, check);

        return isFirst ? check : enumChecks[enumType];
    }

    private static bool IsValueOf(
        TypedConstant target,
        INamedTypeSymbol enumType)
    {
        return target.Kind == TypedConstantKind.Enum && SymbolEqualityComparer.Default.Equals(target.Type, enumType);
    }

    // Returns the enums among the dictionary keys and at the end of the path.
    private static List<INamedTypeSymbol> Reached(
        ItemPath path,
        KnownSymbols symbols,
        bool stopsAtRecursion)
    {
        List<INamedTypeSymbol> enums = [];

        void addIfChoice(ITypeSymbol? type)
        {
            if (type is INamedTypeSymbol named
                && TypeShape.KindOf(named, symbols) == ShapeKind.Choice
                && !enums.Contains(named, SymbolEqualityComparer.Default))
            {
                enums.Add(named);
            }
        }

        foreach (var level in path.Levels)
        {
            if (stopsAtRecursion && level.IsRecursive)
            {
                return enums;
            }

            addIfChoice(level.Key);
        }

        addIfChoice(path.End);
        return enums;
    }
}
