using System.Globalization;

namespace AslHelp.Options.Numbers;

/// <summary>
///     1 bound of a <c>[Range]</c>, as decimal text and as a <see cref="double"/>.
/// </summary>
/// <remarks>
///     The analyzer links this file to read the bounds of a <c>[Range]</c> the way the reader does.
/// </remarks>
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

    /// <summary>
    ///     Returns whether a range doesn't contain any number.
    /// </summary>
    public static bool IsUpsideDown(
        RangeBound minimum,
        RangeBound maximum)
    {
        // A minimum of positive infinity or a maximum of negative infinity is upside down too, because no number is
        // in that range.
        return minimum.IsInfinite || maximum.IsInfinite
            ? minimum.Double > maximum.Double || double.IsPositiveInfinity(minimum.Double) || double.IsNegativeInfinity(maximum.Double)
            : ExactNumber.Compare(minimum.Text, maximum.Text) > 0;
    }

    /// <summary>
    ///     Reads a bound from an <see cref="int"/>, a <see cref="double"/> or invariant text, as the constructors of
    ///     <c>RangeAttribute</c> pass it.
    /// </summary>
    /// <returns>
    ///     <see langword="true"/> for a number, or <see langword="false"/> for NaN, text that isn't a number or a value
    ///     of another type.
    /// </returns>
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
