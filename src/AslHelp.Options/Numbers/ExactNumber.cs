using System;
using System.Globalization;

namespace AslHelp.Options.Numbers;

/// <summary>
///     Compares numbers written as decimal text, exactly as written, and writes .NET numbers as such text.
/// </summary>
/// <remarks>
///     A text is a JSON number or the invariant text of a .NET number: an optional sign, digits with an optional
///     fraction, and an optional exponent. A JSON Schema validator compares the numbers of a document against the
///     bounds of a schema the same way, so a bound applies to exactly the documents the schema takes.
/// </remarks>
internal static class ExactNumber
{
    /// <summary>
    ///     The largest exponent a parser counts up to.
    /// </summary>
    /// <remarks>
    ///     The limit is 1 past <see cref="uint.MaxValue"/>. A string can't have more than <see cref="int.MaxValue"/>
    ///     fraction digits, so an exponent at the limit stays past every range a check uses, even after the count of
    ///     fraction digits is taken off. A larger exponent returns the same result as the limit.
    /// </remarks>
    public const long ExponentLimit = (long)uint.MaxValue + 1;

    /// <summary>
    ///     Returns a negative number, zero or a positive number as <paramref name="left"/> is less than, equal to or
    ///     greater than <paramref name="right"/>.
    /// </summary>
    public static int Compare(
        string left,
        string right)
    {
        var a = Parsed.From(left);
        var b = Parsed.From(right);

        if (a.Sign != b.Sign)
        {
            return a.Sign.CompareTo(b.Sign);
        }

        int magnitude = CompareMagnitude(in a, in b);
        return a.Sign < 0 ? -magnitude : magnitude;
    }

    /// <summary>
    ///     Compares the absolute values of 2 numbers.
    /// </summary>
    public static int CompareMagnitude(
        in Parsed left,
        in Parsed right)
    {
        if (left.Sign == 0 || right.Sign == 0)
        {
            return Math.Abs(left.Sign).CompareTo(Math.Abs(right.Sign));
        }

        if (left.Exponent != right.Exponent)
        {
            return left.Exponent.CompareTo(right.Exponent);
        }

        for (int i = 0; i < Math.Max(left.DigitCount, right.DigitCount); i++)
        {
            int difference = left.DigitAt(i) - right.DigitAt(i);

            if (difference != 0)
            {
                return difference;
            }
        }

        return 0;
    }

    /// <summary>
    ///     Checks whether System.Text.Json reads a number text with its exponent as a <see cref="decimal"/> on every
    ///     framework.
    /// </summary>
    /// <remarks>
    ///     System.Text.Json on .NET Framework fails to read a decimal whose exponent, counted for its digits as 1 whole
    ///     number, is above 2147483647, such as <c>0e2147483648</c>. It also fails when the exponent as written is below
    ///     -4294967295, such as <c>1e-4294967296</c>, while it reads <c>1e-4294967295</c> as 0. System.Text.Json on .NET
    ///     reads all 3. The reader fails for both on every framework because a document has to read the same everywhere.
    /// </remarks>
    public static bool ExponentFitsDecimal(Parsed number)
    {
        return number.WholeExponent <= int.MaxValue && number.WrittenExponent >= -uint.MaxValue;
    }

    /// <summary>
    ///     Checks whether System.Text.Json reads a number text with its exponent as a <see cref="double"/> or a
    ///     <see cref="float"/> on every framework.
    /// </summary>
    /// <remarks>
    ///     The check counts the exponent for the digits as 1 whole number. The exponent of <c>1.5e-3</c> counts as -4
    ///     that way, because it's <c>15e-4</c>. System.Text.Json on .NET Framework fails to read a double whose exponent
    ///     counted that way is past ±2147483647, such as <c>0e2147483648</c> or <c>1e-2147483648</c>. System.Text.Json
    ///     on .NET reads both. The reader fails for them on every framework because a document has to read the same
    ///     everywhere.
    /// </remarks>
    public static bool ExponentFitsDouble(Parsed number)
    {
        return number.WholeExponent is >= -int.MaxValue and <= int.MaxValue;
    }

    /// <summary>
    ///     Returns the shortest text from 15 digits up that reads back as the same finite double.
    /// </summary>
    /// <remarks>
    ///     "R" returns the shortest text on .NET but up to 17 digits on .NET Framework, so it isn't used.
    /// </remarks>
    public static string Text(double number)
    {
        for (int digits = 15; digits < 17; digits++)
        {
            string text = number.ToString(Format(digits), CultureInfo.InvariantCulture);

            // .NET Framework fails to parse a text past the range, such as the 15 digits of double.MaxValue.
            if (double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double back) && back == number)
            {
                return text;
            }
        }

        return number.ToString("G17", CultureInfo.InvariantCulture);
    }

    /// <summary>
    ///     Returns the shortest text from 6 digits up that reads back as the same finite float.
    /// </summary>
    public static string Text(float number)
    {
        for (int digits = 6; digits < 9; digits++)
        {
            string text = number.ToString(Format(digits), CultureInfo.InvariantCulture);

            if (float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out float back) && back == number)
            {
                return text;
            }
        }

        return number.ToString("G9", CultureInfo.InvariantCulture);
    }

    private static string Format(int digits)
    {
        return "G" + digits.ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>
    ///     A number as 0.d1d2…dn × 10^<see cref="Exponent"/>, with d1 not 0 and dn not 0.
    /// </summary>
    public readonly struct Parsed
    {
        private readonly string _text;
        private readonly int _integerStart;
        private readonly int _integerLength;
        private readonly int _fractionStart;
        private readonly int _first;

        private Parsed(
            string text,
            int integerStart,
            int integerLength,
            int fractionStart,
            int first,
            int digitCount,
            long exponent,
            int sign,
            long writtenExponent,
            long wholeExponent)
        {
            _text = text;
            _integerStart = integerStart;
            _integerLength = integerLength;
            _fractionStart = fractionStart;
            _first = first;
            DigitCount = digitCount;
            Exponent = exponent;
            Sign = sign;
            WholeExponent = wholeExponent;
            WrittenExponent = writtenExponent;
        }

        /// <summary>
        ///     The number of significant digits.
        /// </summary>
        public int DigitCount { get; }

        /// <summary>
        ///     The exponent of the number written as 0.d1d2…dn.
        /// </summary>
        public long Exponent { get; }

        /// <summary>
        ///     -1, 0 or 1.
        /// </summary>
        public int Sign { get; }

        /// <summary>
        ///     The exponent of the number with its digits as 1 whole number, as written.
        /// </summary>
        public long WholeExponent { get; }

        /// <summary>
        ///     The exponent as written, such as -3 for <c>1.5e-3</c>.
        /// </summary>
        public long WrittenExponent { get; }

        /// <summary>
        ///     Parses a number text.
        /// </summary>
        public static Parsed From(string text)
        {
            int i = 0;
            bool isNegative = i < text.Length && text[i] == '-';

            if (i < text.Length && text[i] is '-' or '+')
            {
                i++;
            }

            int integerStart = i;
            i = SkipDigits(text, i);
            int integerLength = i - integerStart;
            int fractionStart = i;
            int fractionLength = 0;

            if (i < text.Length && text[i] == '.')
            {
                fractionStart = ++i;
                i = SkipDigits(text, i);
                fractionLength = i - fractionStart;
            }

            long exponent = 0;

            if (i < text.Length && text[i] is 'e' or 'E')
            {
                i++;
                bool isNegativeExponent = i < text.Length && text[i] == '-';

                if (i < text.Length && text[i] is '-' or '+')
                {
                    i++;
                }

                for (; i < text.Length && text[i] is >= '0' and <= '9'; i++)
                {
                    exponent = Math.Min((exponent * 10) + (text[i] - '0'), ExponentLimit);
                }

                exponent = isNegativeExponent ? -exponent : exponent;
            }

            long wholeExponent = exponent - fractionLength;
            Parsed digits = new(text, integerStart, integerLength, fractionStart, 0, integerLength + fractionLength, 0, 0, exponent, wholeExponent);
            int first = 0;

            while (first < digits.DigitCount && digits.RawDigitAt(first) == '0')
            {
                first++;
            }

            if (first == digits.DigitCount)
            {
                return new(text, 0, 0, 0, 0, 0, 0, 0, exponent, wholeExponent);
            }

            int last = digits.DigitCount - 1;

            while (digits.RawDigitAt(last) == '0')
            {
                last--;
            }

            return new(
                text,
                integerStart,
                integerLength,
                fractionStart,
                first,
                last - first + 1,
                integerLength - first + exponent,
                isNegative ? -1 : 1,
                exponent,
                wholeExponent);
        }

        /// <summary>
        ///     Returns the significant digit at the index, or 0 past the last digit.
        /// </summary>
        public int DigitAt(int index)
        {
            return index < DigitCount ? RawDigitAt(_first + index) - '0' : 0;
        }

        private static int SkipDigits(
            string text,
            int i)
        {
            while (i < text.Length && text[i] is >= '0' and <= '9')
            {
                i++;
            }

            return i;
        }

        // Reads the digits of the integer part and the fraction as one run.
        private char RawDigitAt(int index)
        {
            return index < _integerLength ? _text[_integerStart + index] : _text[_fractionStart + index - _integerLength];
        }
    }
}
