using Microsoft.CodeAnalysis;
using System.Collections.Immutable;

namespace AslHelp.Options.Analyzers;

/// <summary>
///     The diagnostics of <see cref="OptionsAnalyzer"/>, 1 for each message of the reader that a declaration alone can cause.
/// </summary>
/// <remarks>
///     Several descriptors share 1 ID, so a project turns off a rule group with 1 ID. The help link of an ID points at
///     the heading of that ID in the package readme.
/// </remarks>
internal static class OptionsDescriptors
{
    private const string Category = "AslHelp.Options";
    private const string HelpLink = "https://github.com/asl-help/AslHelp.Shared/blob/main/src/AslHelp.Options/readme.md#";

    public static readonly DiagnosticDescriptor AbstractType = Create("ASLOPT010", nameof(SR.TypeTitle), nameof(SR.AbstractType));
    public static readonly DiagnosticDescriptor AliasEmpty = Create("ASLOPT006", nameof(SR.AliasTitle), nameof(SR.AliasEmpty));
    public static readonly DiagnosticDescriptor AliasNeedsMember = Create("ASLOPT006", nameof(SR.AliasTitle), nameof(SR.AliasNeedsMember));
    public static readonly DiagnosticDescriptor AliasOfAnotherType = Create("ASLOPT006", nameof(SR.AliasTitle), nameof(SR.AliasOfAnotherType));
    public static readonly DiagnosticDescriptor AliasOnNonChoice = Create("ASLOPT006", nameof(SR.AliasTitle), nameof(SR.AliasOnNonChoice));
    public static readonly DiagnosticDescriptor ChoiceNameClash = Create("ASLOPT007", nameof(SR.ChoiceTitle), nameof(SR.ChoiceNameClash));
    public static readonly DiagnosticDescriptor ChoiceNameEmpty = Create("ASLOPT007", nameof(SR.ChoiceTitle), nameof(SR.ChoiceNameEmpty));
    public static readonly DiagnosticDescriptor DictionaryKeyType = Create("ASLOPT010", nameof(SR.TypeTitle), nameof(SR.DictionaryKeyType));
    public static readonly DiagnosticDescriptor EnumWithoutMembers = Create("ASLOPT007", nameof(SR.ChoiceTitle), nameof(SR.EnumWithoutMembers));
    public static readonly DiagnosticDescriptor KeyEmpty = Create("ASLOPT005", nameof(SR.KeyTitle), nameof(SR.KeyEmpty));
    public static readonly DiagnosticDescriptor KeyWithColon = Create("ASLOPT005", nameof(SR.KeyTitle), nameof(SR.KeyWithColon));
    public static readonly DiagnosticDescriptor LengthsContradict = Create("ASLOPT002", nameof(SR.LengthsTitle), nameof(SR.LengthsContradict));
    public static readonly DiagnosticDescriptor LengthsInvalid = Create("ASLOPT002", nameof(SR.LengthsTitle), nameof(SR.LengthsInvalid));
    public static readonly DiagnosticDescriptor NumberHandling = Create("ASLOPT010", nameof(SR.TypeTitle), nameof(SR.NumberHandling));
    public static readonly DiagnosticDescriptor PatternDialect = Create("ASLOPT004", nameof(SR.PatternTitle), nameof(SR.PatternDialect));
    public static readonly DiagnosticDescriptor PatternEmpty = Create("ASLOPT004", nameof(SR.PatternTitle), nameof(SR.PatternEmpty));
    public static readonly DiagnosticDescriptor PatternInvalid = Create("ASLOPT004", nameof(SR.PatternTitle), nameof(SR.PatternInvalid));
    public static readonly DiagnosticDescriptor PolymorphicType = Create("ASLOPT010", nameof(SR.TypeTitle), nameof(SR.PolymorphicType));
    public static readonly DiagnosticDescriptor PopulatedArray = Create("ASLOPT010", nameof(SR.TypeTitle), nameof(SR.PopulatedArray));
    public static readonly DiagnosticDescriptor RangeBoundsInvalid = Create("ASLOPT003", nameof(SR.RangeTitle), nameof(SR.RangeBoundsInvalid));
    public static readonly DiagnosticDescriptor RangeMinimumAboveMaximum =
        Create("ASLOPT003", nameof(SR.RangeTitle), nameof(SR.RangeMinimumAboveMaximum));
    public static readonly DiagnosticDescriptor RequiredAnyOfUnknownMember =
        Create("ASLOPT009", nameof(SR.RequiredAnyOfTitle), nameof(SR.RequiredAnyOfUnknownMember));
    public static readonly DiagnosticDescriptor RequiredAnyOfWithoutMembers =
        Create("ASLOPT009", nameof(SR.RequiredAnyOfTitle), nameof(SR.RequiredAnyOfWithoutMembers));
    public static readonly DiagnosticDescriptor RequiredWhenDefaultUnknown =
        Create("ASLOPT008", nameof(SR.RequiredWhenTitle), nameof(SR.RequiredWhenDefaultUnknown));
    public static readonly DiagnosticDescriptor RequiredWhenNoValues =
        Create("ASLOPT008", nameof(SR.RequiredWhenTitle), nameof(SR.RequiredWhenNoValues));
    public static readonly DiagnosticDescriptor RequiredWhenSelf = Create("ASLOPT008", nameof(SR.RequiredWhenTitle), nameof(SR.RequiredWhenSelf));
    public static readonly DiagnosticDescriptor RequiredWhenSiblingType =
        Create("ASLOPT008", nameof(SR.RequiredWhenTitle), nameof(SR.RequiredWhenSiblingType));
    public static readonly DiagnosticDescriptor RequiredWhenUnknownMember =
        Create("ASLOPT008", nameof(SR.RequiredWhenTitle), nameof(SR.RequiredWhenUnknownMember));
    public static readonly DiagnosticDescriptor RequiredWhenValueNotMember =
        Create("ASLOPT008", nameof(SR.RequiredWhenTitle), nameof(SR.RequiredWhenValueNotMember));
    public static readonly DiagnosticDescriptor RequiredWhenValueType =
        Create("ASLOPT008", nameof(SR.RequiredWhenTitle), nameof(SR.RequiredWhenValueType));
    public static readonly DiagnosticDescriptor RuleDoesNotFit = Create("ASLOPT001", nameof(SR.RuleFitTitle), nameof(SR.RuleDoesNotFit));
    public static readonly DiagnosticDescriptor RuleOnConvertedType = Create("ASLOPT001", nameof(SR.RuleFitTitle), nameof(SR.RuleOnConvertedType));
    public static readonly DiagnosticDescriptor TupleType = Create("ASLOPT010", nameof(SR.TypeTitle), nameof(SR.TupleType));
    public static readonly DiagnosticDescriptor UnsupportedType = Create("ASLOPT010", nameof(SR.TypeTitle), nameof(SR.UnsupportedType));

    /// <summary>
    ///     Every descriptor, in the order of their IDs.
    /// </summary>
    public static ImmutableArray<DiagnosticDescriptor> All { get; } =
    [
        RuleDoesNotFit,
        RuleOnConvertedType,
        LengthsContradict,
        LengthsInvalid,
        RangeBoundsInvalid,
        RangeMinimumAboveMaximum,
        PatternDialect,
        PatternEmpty,
        PatternInvalid,
        KeyEmpty,
        KeyWithColon,
        AliasEmpty,
        AliasNeedsMember,
        AliasOfAnotherType,
        AliasOnNonChoice,
        ChoiceNameClash,
        ChoiceNameEmpty,
        EnumWithoutMembers,
        RequiredWhenDefaultUnknown,
        RequiredWhenNoValues,
        RequiredWhenSelf,
        RequiredWhenSiblingType,
        RequiredWhenUnknownMember,
        RequiredWhenValueNotMember,
        RequiredWhenValueType,
        RequiredAnyOfUnknownMember,
        RequiredAnyOfWithoutMembers,
        AbstractType,
        DictionaryKeyType,
        NumberHandling,
        PolymorphicType,
        PopulatedArray,
        TupleType,
        UnsupportedType,
    ];

    private static DiagnosticDescriptor Create(
        string id,
        string titleKey,
        string messageKey)
    {
        // Links the ID in small letters, because GitHub builds the anchor of a heading from its text in small letters.
#pragma warning disable CA1308
        string helpLinkUri = HelpLink + id.ToLowerInvariant();
#pragma warning restore CA1308

        return new(
            id,
            new LocalizableResourceString(titleKey, SR.ResourceManager, typeof(SR)),
            new LocalizableResourceString(messageKey, SR.ResourceManager, typeof(SR)),
            Category,
            DiagnosticSeverity.Warning,
            isEnabledByDefault: true,
            helpLinkUri: helpLinkUri);
    }
}
