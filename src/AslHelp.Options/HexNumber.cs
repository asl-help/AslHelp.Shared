using System;
using System.Globalization;
using System.Text.Json;

namespace AslHelp.Options;

/// <summary>
///     Provides methods that read a 32-bit integer written as a JSON number or as a <c>"0x"</c> hex string.
/// </summary>
/// <remarks>
///     JSON has no hex literal, so a document writes a hex value as a string such as <c>"0x4D0"</c> or <c>"-0x10"</c>.
///     Both spellings take the range of <see cref="int"/>, so a hex value past <c>0x7FFFFFFF</c> fails instead of
///     reading as a negative number.
/// </remarks>
public static class HexNumber
{
    private const string Prefix = "0x";

    /// <summary>
    ///     Converts a <c>"0x"</c> hex string to the integer it spells.
    /// </summary>
    /// <param name="text">The text to convert, such as <c>"0x4D0"</c> or <c>"-0x10"</c>.</param>
    /// <param name="label">The name of the value in an error, such as <c>"The offset 'size'"</c>.</param>
    /// <returns>
    ///     The integer <paramref name="text"/> spells.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="text"/> or <paramref name="label"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="JsonException">
    ///     <paramref name="text"/> isn't a <c>"0x"</c> hex string.
    ///     <para>-or-</para>
    ///     <paramref name="text"/> is outside the range of <see cref="int"/>.
    /// </exception>
    public static int Parse(string text, string label)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(label);

        return TryParse(text, out int value, out bool isOutOfRange)
            ? value
            : throw new JsonException(isOutOfRange ? SR.FormatHexNumberOutOfRange(label, text) : SR.FormatHexNumberInvalid(label, text));
    }

    /// <summary>
    ///     Converts a JSON number or a <c>"0x"</c> hex string to the integer it spells.
    /// </summary>
    /// <param name="element">The element to convert.</param>
    /// <param name="label">The name of the value in an error, such as <c>"The offset 'size'"</c>.</param>
    /// <returns>
    ///     The integer <paramref name="element"/> spells.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="label"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="JsonException">
    ///     <paramref name="element"/> is neither a number nor a <c>"0x"</c> hex string.
    ///     <para>-or-</para>
    ///     <paramref name="element"/> is a number with a fractional part.
    ///     <para>-or-</para>
    ///     <paramref name="element"/> is outside the range of <see cref="int"/>.
    /// </exception>
    public static int Parse(JsonElement element, string label)
    {
        ArgumentNullException.ThrowIfNull(label);

        return element.ValueKind switch
        {
            JsonValueKind.Number => element.TryGetInt32(out int number)
                ? number
                : throw new JsonException(IsFraction(element)
                    ? SR.FormatHexNumberNotWhole(label, element.GetRawText())
                    : SR.FormatHexNumberOutOfRange(label, element.GetRawText())),
            JsonValueKind.String => Parse(element.GetString()!, label),
            _ => throw new JsonException(SR.FormatHexNumberNotANumberOrString(label)),
        };
    }

    // Checks whether a JSON number that doesn't read as an int has a fractional part, which tells a value such as 1.5
    // apart from a whole number past the range of int. A number too large for a decimal is whole.
    internal static bool IsFraction(JsonElement number)
    {
        return number.TryGetDecimal(out decimal value) && IsFraction(value);
    }

    internal static bool IsFraction(decimal number)
    {
        return decimal.Truncate(number) != number;
    }

    // Accepts exactly what the schema allows, which is `^-?0x[a-fA-F0-9]+$`.
    internal static bool TryParse(string text, out int value, out bool isOutOfRange)
    {
        value = 0;
        isOutOfRange = false;

        bool isNegative = text.StartsWith("-", StringComparison.Ordinal);
        int start = isNegative ? 1 : 0;

        if (string.CompareOrdinal(text, start, Prefix, 0, Prefix.Length) != 0
            || text.Length == start + Prefix.Length
            || !IsHex(text, start + Prefix.Length))
        {
            return false;
        }

        // Reads into a long and checks the range, so a value past the range of int fails instead of wrapping.
        if (!long.TryParse(text[(start + Prefix.Length)..], NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out long magnitude)
            || magnitude < 0
            || (isNegative ? -magnitude : magnitude) is < int.MinValue or > int.MaxValue)
        {
            isOutOfRange = true;
            return false;
        }

        value = (int)(isNegative ? -magnitude : magnitude);
        return true;
    }

    private static bool IsHex(string text, int start)
    {
        for (int i = start; i < text.Length; i++)
        {
            if (!Uri.IsHexDigit(text[i]))
            {
                return false;
            }
        }

        return true;
    }
}
