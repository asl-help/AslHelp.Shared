using AslHelp.Options.Numbers;
using System;
using System.ComponentModel.DataAnnotations;
using System.Reflection;
using System.Text.RegularExpressions;

namespace AslHelp.Options.Contracts;

/// <summary>
///     Represents a rule from a validation attribute.
/// </summary>
internal abstract class ValueRule(ValidationAttribute attribute)
{
    // Only runs for an `AttributeRule`, because the built-in attributes check a value differently on each framework.
    public ValidationAttribute Attribute { get; } = attribute;

    public bool HasAuthorMessage => Attribute.ErrorMessage is not null || Attribute.ErrorMessageResourceName is not null;

    public string FormatAuthorMessage(string quotedPath)
    {
        return Attribute.FormatErrorMessage(quotedPath);
    }
}

internal sealed class RangeRule : ValueRule
{
    // Read through reflection, because the properties only exist on .NET 8 and later, where the `netstandard2.0` asset can also run.
    private static readonly PropertyInfo? _minimumIsExclusiveProperty = typeof(RangeAttribute).GetProperty("MinimumIsExclusive");
    private static readonly PropertyInfo? _maximumIsExclusiveProperty = typeof(RangeAttribute).GetProperty("MaximumIsExclusive");

    private RangeRule(
        RangeAttribute attribute,
        RangeBound minimum,
        RangeBound maximum) : base(attribute)
    {
        Minimum = minimum;
        Maximum = maximum;
        MinimumIsExclusive = _minimumIsExclusiveProperty?.GetValue(attribute) is true;
        MaximumIsExclusive = _maximumIsExclusiveProperty?.GetValue(attribute) is true;
    }

    public RangeBound Maximum { get; }

    public bool MaximumIsExclusive { get; }

    public RangeBound Minimum { get; }

    public bool MinimumIsExclusive { get; }

    /// <summary>
    ///     Creates the rule, or returns <see langword="null"/> when the bounds aren't numbers.
    /// </summary>
    public static RangeRule? Create(RangeAttribute attribute)
    {
        return RangeBound.TryCreate(attribute.Minimum, out var minimum) && RangeBound.TryCreate(attribute.Maximum, out var maximum)
            ? new(attribute, minimum, maximum)
            : null;
    }

    public bool Admits(string number)
    {
        return (Minimum.IsInfinite || (ExactNumber.Compare(number, Minimum.Text) is var low && (MinimumIsExclusive ? low > 0 : low >= 0)))
            && (Maximum.IsInfinite || (ExactNumber.Compare(number, Maximum.Text) is var high && (MaximumIsExclusive ? high < 0 : high <= 0)));
    }
}

/// <summary>
///     Represents a <c>[StringLength]</c>, counted in code points.
/// </summary>
internal sealed class LengthRule(
    StringLengthAttribute attribute) : ValueRule(attribute)
{
    public int Maximum { get; } = attribute.MaximumLength;

    public int Minimum { get; } = attribute.MinimumLength;
}

/// <summary>
///     Represents a <c>[MinLength]</c> or <c>[MaxLength]</c>, with 0 or <see cref="int.MaxValue"/> for the bound it
///     doesn't set.
/// </summary>
internal sealed class CountRule(
    ValidationAttribute attribute,
    int minimum,
    int maximum) : ValueRule(attribute)
{
    public int Maximum { get; } = maximum;

    public int Minimum { get; } = minimum;
}

internal sealed class PatternRule(
    RegularExpressionAttribute attribute,
    Regex regex) : ValueRule(attribute)
{
    public string Pattern => ((RegularExpressionAttribute)Attribute).Pattern;

    public Regex Regex { get; } = regex;
}

internal sealed class RequiredRule(
    RequiredAttribute attribute) : ValueRule(attribute)
{
    public bool AllowEmptyStrings { get; } = attribute.AllowEmptyStrings;
}

/// <summary>
///     Represents any other validation attribute, which runs on the bound value.
/// </summary>
internal sealed class AttributeRule(
    ValidationAttribute attribute) : ValueRule(attribute);
