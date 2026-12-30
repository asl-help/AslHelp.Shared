using System;
using System.Globalization;

namespace AslHelp.Options.Numbers;

internal enum WholeNumberStatus
{
    Ok,
    Invalid,
    NotWhole,
    OutOfRange,
}

/// <summary>
///     Represents a whole number, read without rounding from a JSON number or a <c>"0x"</c> hex text.
/// </summary>
internal readonly record struct WholeNumber(
    bool IsNegative,
    ulong Magnitude)
{
    private const string HexPrefix = "0x";

    // `ulong.MaxValue` has 20 digits.
    private const int MaxDigits = 20;

    /// <summary>
    ///     Reads a JSON number, which can be written as <c>1.0</c> or <c>1e2</c>, because JSON Schema counts them as
    ///     whole.
    /// </summary>
    public static WholeNumberStatus TryReadNumber(ReadOnlySpan<char> text, out WholeNumber number)
    {
        number = default;

        int position = 0;
        bool isNegative = position < text.Length && text[position] == '-';

        if (isNegative)
        {
            position++;
        }

        int integerStart = position;
        position = SkipDigits(text, position);
        var integerDigits = text[integerStart..position];

        if (integerDigits.IsEmpty || (integerDigits.Length > 1 && integerDigits[0] == '0'))
        {
            return WholeNumberStatus.Invalid;
        }

        var fractionDigits = ReadOnlySpan<char>.Empty;

        if (position < text.Length && text[position] == '.')
        {
            int fractionStart = ++position;
            position = SkipDigits(text, position);
            fractionDigits = text[fractionStart..position];

            if (fractionDigits.IsEmpty)
            {
                return WholeNumberStatus.Invalid;
            }
        }

        long exponent = 0;

        if (position < text.Length && text[position] is 'e' or 'E')
        {
            if (!TryReadExponent(text, ref position, out exponent))
            {
                return WholeNumberStatus.Invalid;
            }
        }

        if (position != text.Length)
        {
            return WholeNumberStatus.Invalid;
        }

        return ToWholeNumber(isNegative, integerDigits, fractionDigits, exponent - fractionDigits.Length, out number);
    }

    /// <summary>
    ///     Reads a hex text, such as <c>0x4D0</c> or <c>-0x10</c>, and keeps the sign even for <c>-0x0</c>.
    /// </summary>
    public static WholeNumberStatus TryReadHex(ReadOnlySpan<char> text, out WholeNumber number)
    {
        number = default;

        bool isNegative = !text.IsEmpty && text[0] == '-';
        var unsigned = isNegative ? text[1..] : text;

        if (!unsigned.StartsWith(HexPrefix.AsSpan(), StringComparison.OrdinalIgnoreCase) || unsigned.Length == HexPrefix.Length)
        {
            return WholeNumberStatus.Invalid;
        }

        ulong magnitude = 0;
        bool isOutOfRange = false;

        foreach (char digit in unsigned[HexPrefix.Length..])
        {
            int value = HexDigitValue(digit);

            if (value < 0)
            {
                return WholeNumberStatus.Invalid;
            }

            isOutOfRange |= magnitude > ulong.MaxValue >> 4;
            magnitude = unchecked((magnitude << 4) | (uint)value);
        }

        if (isOutOfRange)
        {
            return WholeNumberStatus.OutOfRange;
        }

        number = new(isNegative, magnitude);
        return WholeNumberStatus.Ok;
    }

    public bool IsBetween(
        long minimum,
        ulong maximum)
    {
        if (!IsNegative || Magnitude == 0)
        {
            return Magnitude <= maximum;
        }

        ulong minimumMagnitude = minimum >= 0 ? 0 : unchecked((ulong)-(minimum + 1)) + 1;
        return minimum < 0 && Magnitude <= minimumMagnitude;
    }

    /// <summary>
    ///     Returns the number as a <see cref="long"/>, without a range check.
    /// </summary>
    public long ToInt64()
    {
        return IsNegative ? unchecked(-(long)Magnitude) : (long)Magnitude;
    }

    public override string ToString()
    {
        string digits = Magnitude.ToString(CultureInfo.InvariantCulture);
        return IsNegative && Magnitude != 0 ? "-" + digits : digits;
    }

    private static int SkipDigits(
        ReadOnlySpan<char> text,
        int position)
    {
        while (position < text.Length && text[position] is >= '0' and <= '9')
        {
            position++;
        }

        return position;
    }

    private static bool TryReadExponent(
        ReadOnlySpan<char> text,
        ref int position,
        out long exponent)
    {
        exponent = 0;
        position++;

        bool isNegative = position < text.Length && text[position] == '-';

        if (position < text.Length && text[position] is '-' or '+')
        {
            position++;
        }

        int start = position;

        for (; position < text.Length && text[position] is >= '0' and <= '9'; position++)
        {
            exponent = Math.Min((exponent * 10) + (text[position] - '0'), ExactNumber.ExponentLimit);
        }

        if (isNegative)
        {
            exponent = -exponent;
        }

        return position > start;
    }

    private static WholeNumberStatus ToWholeNumber(
        bool isNegative,
        ReadOnlySpan<char> integerDigits,
        ReadOnlySpan<char> fractionDigits,
        long exponent,
        out WholeNumber number)
    {
        number = default;

        // The value is `digits` × 10^`exponent`.
        var digits = new DigitRow(integerDigits, fractionDigits).TrimZeros(ref exponent);

        if (digits.Length == 0)
        {
            number = new(IsNegative: false, 0);
            return WholeNumberStatus.Ok;
        }

        // A negative exponent always leaves a fraction, because the last digit isn't 0.
        if (exponent < 0)
        {
            return WholeNumberStatus.NotWhole;
        }

        if (digits.Length + exponent > MaxDigits)
        {
            return WholeNumberStatus.OutOfRange;
        }

        int length = digits.Length + (int)exponent;
        ulong magnitude = 0;

        for (int i = 0; i < length; i++)
        {
            uint digit = i < digits.Length ? (uint)(digits[i] - '0') : 0;

            if (magnitude > (ulong.MaxValue - digit) / 10)
            {
                return WholeNumberStatus.OutOfRange;
            }

            magnitude = (magnitude * 10) + digit;
        }

        number = new(isNegative, magnitude);
        return WholeNumberStatus.Ok;
    }

    private static int HexDigitValue(char digit)
    {
        return digit switch
        {
            >= '0' and <= '9' => digit - '0',
            >= 'a' and <= 'f' => digit - 'a' + 10,
            >= 'A' and <= 'F' => digit - 'A' + 10,
            _ => -1,
        };
    }
}

// Joins the integer and fraction digits of a JSON number without copying them.
file readonly ref struct DigitRow
{
    private readonly ReadOnlySpan<char> _integerDigits;
    private readonly ReadOnlySpan<char> _fractionDigits;
    private readonly int _start;
    private readonly int _end;

    public DigitRow(
        ReadOnlySpan<char> integerDigits,
        ReadOnlySpan<char> fractionDigits)
        : this(integerDigits, fractionDigits, 0, integerDigits.Length + fractionDigits.Length)
    {
    }

    private DigitRow(
        ReadOnlySpan<char> integerDigits,
        ReadOnlySpan<char> fractionDigits,
        int start,
        int end)
    {
        _integerDigits = integerDigits;
        _fractionDigits = fractionDigits;
        _start = start;
        _end = end;
    }

    public int Length => _end - _start;

    public char this[int index] => At(_start + index);

    // Drops the leading zeros and moves the trailing zeros into the exponent.
    public DigitRow TrimZeros(ref long exponent)
    {
        int start = _start;
        int end = _end;

        while (start < end && At(start) == '0')
        {
            start++;
        }

        while (end > start && At(end - 1) == '0')
        {
            end--;
            exponent++;
        }

        return new(_integerDigits, _fractionDigits, start, end);
    }

    private char At(int index)
    {
        return index < _integerDigits.Length ? _integerDigits[index] : _fractionDigits[index - _integerDigits.Length];
    }
}
