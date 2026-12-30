using System;
using System.Globalization;

namespace AslHelp.Options.Numbers;

/// <summary>
///     Compares numbers written as decimal text without rounding, and writes .NET numbers as such text.
/// </summary>
internal static class ExactNumber
{
    /// <summary>
    ///     The exponent where counting stops, which stays out of range after up to <see cref="int.MaxValue"/> fraction
    ///     digits are subtracted.
    /// </summary>
    public const long ExponentLimit = (long)uint.MaxValue + 1;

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
    ///     Determines whether System.Text.Json reads the exponent of a <see cref="decimal"/> on every framework.
    /// </summary>
    public static bool ExponentFitsDecimal(Parsed number)
    {
        // Matches the limits on .NET Framework, which fails to read `0e2147483648` and `1e-4294967296`.
        return number.WholeExponent <= int.MaxValue && number.WrittenExponent >= -uint.MaxValue;
    }

    /// <summary>
    ///     Determines whether System.Text.Json reads the exponent of a <see cref="double"/> or a <see cref="float"/> on
    ///     every framework.
    /// </summary>
    public static bool ExponentFitsDouble(Parsed number)
    {
        // Matches the limits on .NET Framework, which fails to read `0e2147483648` and `1e-2147483648`.
        return number.WholeExponent is >= -int.MaxValue and <= int.MaxValue;
    }

    /// <summary>
    ///     Returns the shortest text from 15 digits up that reads back as the same finite double.
    /// </summary>
    public static string Text(double number)
    {
        // Doesn't use `R`, because it doesn't always write the shortest text on .NET Framework.
        for (int digits = 15; digits < 17; digits++)
        {
            string text = number.ToString(Format(digits), CultureInfo.InvariantCulture);

            // Uses `TryParse`, because .NET Framework can't parse a text past the range, such as the 15 digits of `double.MaxValue`.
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
    ///     Represents a number as 0.d1d2…dn × 10^<see cref="Exponent"/>, where d1 and dn aren't 0.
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

        public int DigitCount { get; }

        public long Exponent { get; }

        /// <summary>
        ///     Gets -1, 0 or 1.
        /// </summary>
        public int Sign { get; }

        /// <summary>
        ///     Gets the exponent for the digits as 1 whole number, such as -4 for <c>1.5e-3</c>.
        /// </summary>
        public long WholeExponent { get; }

        /// <summary>
        ///     Gets the exponent as written, such as -3 for <c>1.5e-3</c>.
        /// </summary>
        public long WrittenExponent { get; }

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

        // Treats the digits of the integer part and the fraction as 1 row.
        private char RawDigitAt(int index)
        {
            return index < _integerLength ? _text[_integerStart + index] : _text[_fractionStart + index - _integerLength];
        }
    }
}
