using AslHelp.Options.Numbers;
using System;
using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Reflection;
using System.Text.RegularExpressions;

namespace AslHelp.Options.Contracts;

/// <summary>
///     A rule from a validation attribute, read as a declaration and checked by the options layer itself.
/// </summary>
/// <remarks>
///     Only the properties of the built-in attributes are read, because the attributes check a value differently on
///     each framework. That keeps all 3 assets and the schema in agreement.
/// </remarks>
internal abstract class ValueRule(ValidationAttribute attribute)
{
    public ValidationAttribute Attribute { get; } = attribute;

    /// <summary>
    ///     Whether the author set a message of their own, which then replaces the message of the options layer.
    /// </summary>
    public bool HasAuthorMessage => Attribute.ErrorMessage is not null || Attribute.ErrorMessageResourceName is not null;

    /// <summary>
    ///     Returns the author's message for the path, such as <c>'size'</c>.
    /// </summary>
    public string FormatAuthorMessage(string quotedPath)
    {
        return Attribute.FormatErrorMessage(quotedPath);
    }
}

/// <summary>
///     <c>[Range]</c> on a number, or on the innermost numbers of a list or a dictionary.
/// </summary>
internal sealed class RangeRule : ValueRule
{
    // MinimumIsExclusive and MaximumIsExclusive only exist on .NET 8 and later, and the netstandard2.0 asset can run
    // there, so all 3 assets read them through reflection in this one place.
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
    ///     Reads the bounds, or returns <see langword="null"/> when they aren't numbers.
    /// </summary>
    public static RangeRule? Create(RangeAttribute attribute)
    {
        return RangeBound.TryCreate(attribute.Minimum, out var minimum) && RangeBound.TryCreate(attribute.Maximum, out var maximum)
            ? new(attribute, minimum, maximum)
            : null;
    }

    /// <summary>
    ///     Returns whether a number, written as decimal text, is within the bounds, compared exactly.
    /// </summary>
    public bool Admits(string number)
    {
        return (Minimum.IsInfinite || (ExactNumber.Compare(number, Minimum.Text) is var low && (MinimumIsExclusive ? low > 0 : low >= 0)))
            && (Maximum.IsInfinite || (ExactNumber.Compare(number, Maximum.Text) is var high && (MaximumIsExclusive ? high < 0 : high <= 0)));
    }
}

/// <summary>
///     1 bound of a <c>[Range]</c>, as decimal text and as a <see cref="double"/>.
/// </summary>
/// <param name="Text">
///     The bound as decimal text, which the pass compares against and a message writes. It's exact for an integer or a
///     <see cref="decimal"/>, the shortest text that reads back as the same <see cref="double"/> for a
///     <see cref="double"/> (the same on every framework), and empty for an infinite bound.
/// </param>
/// <param name="Double">The bound as a <see cref="double"/>.</param>
internal readonly record struct RangeBound(
    string Text,
    double Double)
{
    /// <summary>
    ///     Whether the bound is an infinity, which leaves that side of the range open.
    /// </summary>
    public bool IsInfinite => double.IsInfinity(Double);

    public static bool TryCreate(
        object? value,
        out RangeBound bound)
    {
        switch (value)
        {
            case int number:
            {
                bound = new(number.ToString(CultureInfo.InvariantCulture), number);
                return true;
            }
            case double number when !double.IsNaN(number):
            {
                bound = new(double.IsInfinity(number) ? "" : ExactNumber.Text(number), number);
                return true;
            }
            case string text when decimal.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out decimal exact):
            {
                bound = new(exact.ToString(CultureInfo.InvariantCulture), (double)exact);
                return true;
            }
            case string text when double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double number) && !double.IsNaN(number):
            {
                bound = new(double.IsInfinity(number) ? "" : ExactNumber.Text(number), number);
                return true;
            }
            default:
            {
                bound = default;
                return false;
            }
        }
    }
}

/// <summary>
///     <c>[StringLength]</c> on a string, or on the innermost strings of a list or a dictionary, counted in code points.
/// </summary>
internal sealed class LengthRule(
    StringLengthAttribute attribute) : ValueRule(attribute)
{
    public int Maximum { get; } = attribute.MaximumLength;

    public int Minimum { get; } = attribute.MinimumLength;
}

/// <summary>
///     <c>[MinLength]</c> or <c>[MaxLength]</c> on the member's own value: a string, a list or a dictionary.
/// </summary>
/// <param name="attribute">The attribute.</param>
/// <param name="minimum">The least count, or 0.</param>
/// <param name="maximum">The largest count, or <see cref="int.MaxValue"/>.</param>
internal sealed class CountRule(
    ValidationAttribute attribute,
    int minimum,
    int maximum) : ValueRule(attribute)
{
    public int Maximum { get; } = maximum;

    public int Minimum { get; } = minimum;
}

/// <summary>
///     <c>[RegularExpression]</c> on a string, or on the innermost strings of a list or a dictionary.
/// </summary>
/// <remarks>
///     The pattern is read as ECMAScript, so <c>\d</c> only takes ASCII digits. It has to match the whole value, like a
///     JSON schema <c>pattern</c> anchored with <c>^(?:…)$</c>.
/// </remarks>
internal sealed class PatternRule(
    RegularExpressionAttribute attribute,
    Regex regex) : ValueRule(attribute)
{
    public string Pattern => ((RegularExpressionAttribute)Attribute).Pattern;

    public Regex Regex { get; } = regex;
}

/// <summary>
///     <c>[Required]</c>: present, not <see langword="null"/> and, for a string without <c>AllowEmptyStrings</c>, not
///     empty or white space.
/// </summary>
internal sealed class RequiredRule(
    RequiredAttribute attribute) : ValueRule(attribute)
{
    public bool AllowEmptyStrings { get; } = attribute.AllowEmptyStrings;
}

/// <summary>
///     Any other validation attribute, which runs on the member's bound value.
/// </summary>
internal sealed class AttributeRule(
    ValidationAttribute attribute) : ValueRule(attribute);
