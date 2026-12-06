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
///     The result of checking 1 enum, shared by the marked types of a compilation.
/// </summary>
/// <param name="Names">The names and aliases of the enum, or <see langword="null"/> for an enum without members.</param>
/// <param name="Faults">The diagnostics for the enum.</param>
/// <param name="IsInSource">Whether the compilation declares the enum. The faults of such an enum point into it.</param>
internal sealed record EnumCheck(
    Dictionary<string, string>? Names,
    ImmutableArray<EnumFault> Faults,
    bool IsInSource);

/// <summary>
///     A diagnostic for an enum.
/// </summary>
/// <param name="Descriptor">The descriptor of the diagnostic.</param>
/// <param name="Location">The location in the enum, or <see langword="null"/> for an enum outside the compilation.</param>
/// <param name="Arguments">The arguments of the message.</param>
internal sealed record EnumFault(
    DiagnosticDescriptor Descriptor,
    Location? Location,
    object[] Arguments);

/// <summary>
///     Reports the enums that an option reaches and the <c>[ChoiceAlias]</c> attributes on it that the reader throws
///     for, as <c>ChoiceNames</c> and <c>TypeContract.WithOptionAliases</c> of the reader check them.
/// </summary>
/// <remarks>
///     A member name only counts in the check for names that clash when every <c>JsonNamingPolicy</c> of
///     System.Text.Json only changes its letter case, as for a name of 1 word, because the policy belongs to the settings.
///     An enum in the compilation is reported once, at the enum. An enum of another assembly is reported once per marked
///     type, at the first option that reaches it.
/// </remarks>
internal static class ChoiceChecker
{
    /// <summary>
    ///     Reports <c>ASLOPT006</c> and <c>ASLOPT007</c> for the options of a marked type.
    /// </summary>
    public static void Check(
        SymbolAnalysisContext context,
        KnownSymbols symbols,
        ConcurrentDictionary<INamedTypeSymbol, EnumCheck> enumChecks,
        MarkedType markedType)
    {
        Dictionary<INamedTypeSymbol, EnumCheck> ownChecks = [with(SymbolEqualityComparer.Default)];

        foreach (var member in markedType.OwnMembers)
        {
            // A converter on the member reads its whole value, so it doesn't reach an enum.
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

            // A collection that reaches itself through its items doesn't pass an alias on, not even to its enum keys.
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

    // Adds a name and returns the name it clashes with, or null.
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

    // Adds the aliases of an option to the names of an enum they stand for, as TypeContract.WithOptionAliases does.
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

    // Checks the names of an enum in the order the reader adds them: the name of each member, then the aliases.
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

        // Returns the location of an attribute of a member, or of the member, or null for an enum outside the compilation.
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

        foreach (var field in fields)
        {
            foreach (var alias in field.GetAttributes())
            {
                if (!KnownSymbols.Is(alias, symbols.ChoiceAliasAttribute) || KnownSymbols.HasError(alias))
                {
                    continue;
                }

                // [ChoiceAlias(alias)] and [ChoiceAlias(null, alias)] stand for the member they're placed on,
                // [ChoiceAlias(member, alias)] for the given value.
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

    // An alias on an option needs the value it stands for. Each enum that the option reaches has to have that value.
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

            // [ChoiceAlias(alias)] and [ChoiceAlias(null, alias)] leave out the member that the alias stands for.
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

    // Returns the name of a member under the default ChoiceNamingPolicy, KebabCaseLower, when every naming policy of
    // System.Text.Json only changes its letter case, or null. Every policy keeps the letters of an ASCII name that
    // KebabCaseLower doesn't split: no upper-case letter after a lower-case letter or digit, or before a lower-case
    // letter in a run of upper-case letters.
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

    // Returns the check of an enum. Only the 1 call per compilation that adds the check sets isFirst.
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
        isFirst = enumChecks.TryAdd(enumType, check);

        return isFirst ? check : enumChecks[enumType];
    }

    private static bool IsValueOf(
        TypedConstant target,
        INamedTypeSymbol enumType)
    {
        return target.Kind == TypedConstantKind.Enum && SymbolEqualityComparer.Default.Equals(target.Type, enumType);
    }

    // Returns the enums that the reader reaches from a type: the type itself, the items of a list and the keys and values
    // of a dictionary. TypeContract.WithOptionAliases stops at a collection that reaches itself.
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
