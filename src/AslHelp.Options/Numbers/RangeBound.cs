using System.Globalization;

namespace AslHelp.Options.Numbers;

/// <summary>
///     Represents a bound of a <c>[Range]</c>.
/// </summary>
/// <param name="Text">The bound as decimal text, which is empty for an infinite bound.</param>
/// <param name="Double">The bound as a <see cref="double"/>.</param>
internal readonly record struct RangeBound(
    string Text,
    double Double)
{
    public bool IsInfinite => double.IsInfinity(Double);

    /// <summary>
    ///     Determines whether no number is between the bounds, both included.
    /// </summary>
    public static bool IsUpsideDown(
        RangeBound minimum,
        RangeBound maximum)
    {
        // Includes a minimum of positive infinity and a maximum of negative infinity, because no number is in such a range.
        return minimum.IsInfinite || maximum.IsInfinite
            ? minimum.Double > maximum.Double || double.IsPositiveInfinity(minimum.Double) || double.IsNegativeInfinity(maximum.Double)
            : ExactNumber.Compare(minimum.Text, maximum.Text) > 0;
    }

    /// <summary>
    ///     Reads a bound that a constructor of <c>RangeAttribute</c> takes.
    /// </summary>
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
