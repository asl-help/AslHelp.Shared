using AslHelp.Options.Numbers;
using System;
using System.Text.Json;

namespace AslHelp.Options;

/// <summary>
///     Provides methods that read an integer written as a number or as a <c>"0x"</c> hex string.
/// </summary>
/// <remarks>
///     The prefix and the digits of a hex string can be in either letter case.
/// </remarks>
public static class HexNumber
{
    /// <summary>
    ///     Converts a whole number or a <c>"0x"</c> hex string to a signed integer.
    /// </summary>
    /// <param name="text">The text to convert, such as <c>1232</c>, <c>0x4D0</c> or <c>-0x10</c>.</param>
    /// <param name="value">The integer if the conversion succeeds, or 0 for a failure.</param>
    /// <returns>
    ///     <see langword="true"/> if <paramref name="text"/> is a hex string or a JSON number with a whole value, such
    ///     as <c>16</c> or <c>1.6e1</c>, and fits in a <see cref="long"/>, or <see langword="false"/> for any other
    ///     text or <see langword="null"/>.
    /// </returns>
    public static bool TryParse(
        string? text,
        out long value)
    {
        return ToInt64(TryRead(text, isSigned: true, out var number), number, out value);
    }

    /// <summary>
    ///     Converts a whole number or a <c>"0x"</c> hex string to an unsigned integer.
    /// </summary>
    /// <param name="text">The text to convert, such as <c>1232</c> or <c>0x4D0</c>.</param>
    /// <param name="value">The integer if the conversion succeeds, or 0 for a failure.</param>
    /// <returns>
    ///     <see langword="true"/> if <paramref name="text"/> is a hex string without a minus sign or a JSON number with
    ///     a whole value, such as <c>16</c> or <c>1.6e1</c>, and fits in a <see cref="ulong"/>, or
    ///     <see langword="false"/> for any other text or <see langword="null"/>.
    /// </returns>
    public static bool TryParse(
        string? text,
        out ulong value)
    {
        return ToUInt64(TryRead(text, isSigned: false, out var number), number, out value);
    }

    /// <summary>
    ///     Converts a JSON number or a <c>"0x"</c> hex string to a signed integer.
    /// </summary>
    /// <param name="element">The element to convert.</param>
    /// <param name="value">The integer if the conversion succeeds, or 0 for a failure.</param>
    /// <returns>
    ///     <see langword="true"/> if <paramref name="element"/> is a hex string or a number with a whole value, such as
    ///     <c>16</c> or <c>1.6e1</c>, and fits in a <see cref="long"/>, or <see langword="false"/> for any other
    ///     element.
    /// </returns>
    public static bool TryParse(
        JsonElement element,
        out long value)
    {
        return ToInt64(TryRead(element, isSigned: true, out var number), number, out value);
    }

    /// <summary>
    ///     Converts a JSON number or a <c>"0x"</c> hex string to an unsigned integer.
    /// </summary>
    /// <param name="element">The element to convert.</param>
    /// <param name="value">The integer if the conversion succeeds, or 0 for a failure.</param>
    /// <returns>
    ///     <see langword="true"/> if <paramref name="element"/> is a hex string without a minus sign or a number with a
    ///     whole value, such as <c>16</c> or <c>1.6e1</c>, and fits in a <see cref="ulong"/>, or
    ///     <see langword="false"/> for any other element.
    /// </returns>
    public static bool TryParse(
        JsonElement element,
        out ulong value)
    {
        return ToUInt64(TryRead(element, isSigned: false, out var number), number, out value);
    }

    // `GetString` throws for an escaped unpaired surrogate, which isn't in a hex string either.
    private static string? ReadString(JsonElement element)
    {
        try
        {
            return element.GetString();
        }
        catch (InvalidOperationException)
        {
            return null;
        }
    }

    private static bool ToInt64(
        bool isRead,
        WholeNumber number,
        out long value)
    {
        bool fits = isRead && number.IsBetween(long.MinValue, long.MaxValue);
        value = fits ? number.ToInt64() : 0;

        return fits;
    }

    private static bool ToUInt64(
        bool isRead,
        WholeNumber number,
        out ulong value)
    {
        bool fits = isRead && number.IsBetween(0, ulong.MaxValue);
        value = fits ? number.Magnitude : 0;

        return fits;
    }

    private static bool TryRead(
        JsonElement element,
        bool isSigned,
        out WholeNumber number)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.Number:
            {
                return WholeNumber.TryReadNumber(element.GetRawText().AsSpan(), out number) == WholeNumberStatus.Ok;
            }
            case JsonValueKind.String:
            {
                return TryReadHex(ReadString(element), isSigned, out number);
            }
            default:
            {
                number = default;
                return false;
            }
        }
    }

    private static bool TryRead(
        string? text,
        bool isSigned,
        out WholeNumber number)
    {
        if (text is null)
        {
            number = default;
            return false;
        }

        var unsigned = text.Length > 0 && text[0] == '-' ? text.AsSpan(1) : text.AsSpan();

        return unsigned.StartsWith("0x".AsSpan(), StringComparison.OrdinalIgnoreCase)
            ? TryReadHex(text, isSigned, out number)
            : WholeNumber.TryReadNumber(text.AsSpan(), out number) == WholeNumberStatus.Ok;
    }

    // Checks the sign too, because `-0x0` is in the range of an unsigned integer but isn't valid for one.
    private static bool TryReadHex(
        string? text,
        bool isSigned,
        out WholeNumber number)
    {
        number = default;
        return text is not null && WholeNumber.TryReadHex(text.AsSpan(), out number) == WholeNumberStatus.Ok && (isSigned || !number.IsNegative);
    }
}
