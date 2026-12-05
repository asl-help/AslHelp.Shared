using AslHelp.Options.Reading.Numbers;
using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Linq;
using System.Text.RegularExpressions;

namespace AslHelp.Options.Contracts;

/// <summary>
///     Builds the rules of a member from its validation attributes and refuses an attribute that doesn't fit the member.
/// </summary>
internal static class MemberRuleBuilder
{
    /// <summary>
    ///     Creates the rules of the validation attributes that the pass runs on the bound value.
    /// </summary>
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

            // MaxLength without an argument has the length -1, which means the largest length allowed.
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

            var rule = RangeRule.Create(range) ?? throw ContractBuilder.Refuse(SR.FormatContractRangeBoundsInvalid(label));

            // An infinite minimum above every number, or maximum below every number, admits nothing either.
            bool isUpsideDown = rule.Minimum.IsInfinite || rule.Maximum.IsInfinite
                ? rule.Minimum.Double > rule.Maximum.Double
                    || double.IsPositiveInfinity(rule.Minimum.Double)
                    || double.IsNegativeInfinity(rule.Maximum.Double)
                : ExactNumber.Compare(rule.Minimum.Text, rule.Maximum.Text) > 0;

            if (isUpsideDown)
            {
                throw ContractBuilder.Refuse(SR.FormatContractRangeMinimumAboveMaximum(label));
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
        var lengths = member.Type is StringContract ? member.ItemRules.OfType<LengthRule>().Select(static rule => (rule.Minimum, rule.Maximum)) : [];
        var bounds = member.CountRules.Select(static rule => (rule.Minimum, rule.Maximum)).Concat(lengths).ToList();

        if (bounds.Count > 1 && bounds.Max(static bound => bound.Minimum) > bounds.Min(static bound => bound.Maximum))
        {
            throw ContractBuilder.Refuse(SR.FormatContractLengthsContradict(member.Label));
        }
    }

    // Anchors the pattern at both ends of the value with \z, which only matches at the very end, as `$` does in a
    // JSON schema, and rewrites it to read as JavaScript reads it.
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
            throw ContractBuilder.Refuse(SR.FormatContractPatternEmpty(label));
        }

        if (JavaScriptPattern.FindDotNetOnly(attribute.Pattern) is { } construct)
        {
            throw ContractBuilder.Refuse(SR.FormatContractPatternDialect(label, attribute.Pattern, construct));
        }

        try
        {
            // Parses the pattern on its own first, so the reason of an invalid pattern points into the author's text.
            _ = new Regex(attribute.Pattern, Options);
            return new($"^(?:{JavaScriptPattern.ToDotNet(attribute.Pattern)})\\z", Options, timeout);
        }
        // Lets the ArgumentOutOfRangeException of Regex for an invalid RegexMatchTimeout through, because that's an
        // error of the settings and not of the pattern.
        catch (ArgumentException exception) when (exception is not ArgumentOutOfRangeException)
        {
            throw ContractBuilder.Refuse(SR.FormatContractPatternInvalid(label, attribute.Pattern, exception.Message), exception);
        }
    }

    // Returns the contract of the values that [Range], [StringLength] and [RegularExpression] check. A recursive
    // collection has no such values, so it returns the collection, and no rule fits a collection.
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

    // The counts on a member's own value, and the lengths of a string member, all apply to one value, so a least count
    // above a largest one fails for every document.

    private static void ThrowIfLengthsInvalid(
        int minimum,
        int maximum,
        string attributeName,
        string label)
    {
        if (minimum < 0 || maximum < 0 || minimum > maximum)
        {
            throw ContractBuilder.Refuse(SR.FormatContractLengthsInvalid(label, attributeName));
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

            throw ContractBuilder.Refuse(type is LeafContract { HasAuthorConverter: true }
                ? SR.FormatContractRuleOnConvertedType(label, attributeName, typeName)
                : SR.FormatContractRuleDoesNotFit(label, attributeName, typeName));
        }
    }
}
