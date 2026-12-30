using AslHelp.Options.Numbers;
using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Linq;
using System.Text.RegularExpressions;

namespace AslHelp.Options.Contracts;

/// <summary>
///     Builds the rules of a member from its validation attributes.
/// </summary>
internal static class MemberRules
{
    public static IEnumerable<AttributeRule> CreateAttributeRules(MemberAttributes attributes)
    {
        return attributes.GetValidation().Where(IsOther).Select(static attribute => new AttributeRule(attribute));
    }

    public static IEnumerable<CountRule> CreateCountRules(
        MemberAttributes attributes,
        TypeContract type,
        string label)
    {
        bool fits = type is StringContract or ListContract or DictionaryContract;

        foreach (var minimum in attributes.Get<MinLengthAttribute>())
        {
            ThrowIfNotFitting(fits, "MinLength", type, label);
            ThrowIfLengthsInvalid(minimum.Length, int.MaxValue, "MinLength", label);

            yield return new CountRule(minimum, minimum.Length, int.MaxValue);
        }

        foreach (var maximum in attributes.Get<MaxLengthAttribute>())
        {
            ThrowIfNotFitting(fits, "MaxLength", type, label);

            // Treats -1 as no limit, because that is the length of a `MaxLength` without an argument.
            int length = maximum.Length == -1 ? int.MaxValue : maximum.Length;
            ThrowIfLengthsInvalid(0, length, "MaxLength", label);

            yield return new CountRule(maximum, 0, length);
        }
    }

    public static IEnumerable<ValueRule> CreateItemRules(
        MemberAttributes attributes,
        TypeContract type,
        string label,
        OptionsReaderSettings settings)
    {
        var innermost = Innermost(type);

        foreach (var range in attributes.Get<RangeAttribute>())
        {
            ThrowIfNotFitting(innermost is IntegerContract or FloatContract or DecimalContract, "Range", type, label);

            var rule = RangeRule.Create(range) ?? throw ContractRefusal.Create(SR.FormatContractRangeBoundsInvalid(label));

            if (RangeBound.IsUpsideDown(rule.Minimum, rule.Maximum))
            {
                throw ContractRefusal.Create(SR.FormatContractRangeMinimumAboveMaximum(label));
            }

            yield return rule;
        }

        foreach (var length in attributes.Get<StringLengthAttribute>())
        {
            ThrowIfNotFitting(innermost is StringContract, "StringLength", type, label);
            ThrowIfLengthsInvalid(length.MinimumLength, length.MaximumLength, "StringLength", label);

            yield return new LengthRule(length);
        }

        foreach (var pattern in attributes.Get<RegularExpressionAttribute>())
        {
            ThrowIfNotFitting(innermost is StringContract, "RegularExpression", type, label);

            yield return new PatternRule(pattern, CreateRegex(pattern, label, settings));
        }
    }

    public static void ThrowIfLengthsContradict(MemberContract member)
    {
        // Adds the lengths of a string, because they apply to the same value as the counts.
        var lengths = member.Type is StringContract ? member.ItemRules.OfType<LengthRule>().Select(static rule => (rule.Minimum, rule.Maximum)) : [];
        var bounds = member.CountRules.Select(static rule => (rule.Minimum, rule.Maximum)).Concat(lengths).ToList();

        if (bounds.Count > 1 && bounds.Max(static bound => bound.Minimum) > bounds.Min(static bound => bound.Maximum))
        {
            throw ContractRefusal.Create(SR.FormatContractLengthsContradict(member.Label));
        }
    }

    private static Regex CreateRegex(
        RegularExpressionAttribute attribute,
        string label,
        OptionsReaderSettings settings)
    {
        var timeout = attribute.MatchTimeoutInMilliseconds switch
        {
            > 0 => TimeSpan.FromMilliseconds(attribute.MatchTimeoutInMilliseconds),
            -1 => Regex.InfiniteMatchTimeout,
            _ => settings.RegexMatchTimeout,
        };

        const RegexOptions Options = RegexOptions.ECMAScript | RegexOptions.CultureInvariant;

        if (attribute.Pattern.Length == 0)
        {
            throw ContractRefusal.Create(SR.FormatContractPatternEmpty(label));
        }

        if (JavaScriptPattern.FindDotNetOnly(attribute.Pattern) is { } construct)
        {
            throw ContractRefusal.Create(SR.FormatContractPatternDialect(label, attribute.Pattern, construct));
        }

        try
        {
            // Parses the pattern as written first, so the reason of an invalid pattern refers to it and not to the rewritten pattern.
            _ = new Regex(attribute.Pattern, Options);
            // Ends with `\z`, because `$` also matches before a line feed at the end.
            return new($"^(?:{JavaScriptPattern.ToDotNet(attribute.Pattern)})\\z", Options, timeout);
        }
        // Lets an `ArgumentOutOfRangeException` through, because an invalid `RegexMatchTimeout` isn't an error of the pattern.
        catch (ArgumentException exception) when (exception is not ArgumentOutOfRangeException)
        {
            throw ContractRefusal.Create(SR.FormatContractPatternInvalid(label, attribute.Pattern, exception.Message), exception);
        }
    }

    // Returns a recursive collection itself, because it doesn't have innermost values.
    private static TypeContract Innermost(TypeContract type)
    {
        while (type is CollectionContract { IsRecursive: false } collection)
        {
            type = collection is ListContract list ? list.Item : ((DictionaryContract)collection).Value;
        }

        return type;
    }

    private static bool IsOther(ValidationAttribute attribute)
    {
        var type = attribute.GetType();

        return type != typeof(RequiredAttribute)
            && type != typeof(RangeAttribute)
            && type != typeof(StringLengthAttribute)
            && type != typeof(MinLengthAttribute)
            && type != typeof(MaxLengthAttribute)
            && type != typeof(RegularExpressionAttribute);
    }

    private static void ThrowIfLengthsInvalid(
        int minimum,
        int maximum,
        string attributeName,
        string label)
    {
        if (minimum < 0 || maximum < 0 || minimum > maximum)
        {
            throw ContractRefusal.Create(SR.FormatContractLengthsInvalid(label, attributeName));
        }
    }

    private static void ThrowIfNotFitting(
        bool fits,
        string attributeName,
        TypeContract type,
        string label)
    {
        if (!fits)
        {
            string typeName = TypeNames.Display(type.Type);

            throw ContractRefusal.Create(type is LeafContract { HasAuthorConverter: true }
                ? SR.FormatContractRuleOnConvertedType(label, attributeName, typeName)
                : SR.FormatContractRuleDoesNotFit(label, attributeName, typeName));
        }
    }
}
