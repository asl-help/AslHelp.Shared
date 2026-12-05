using AslHelp.Options.Reading;
using System;
using System.Text.Json;

namespace AslHelp.Options;

/// <summary>
///     Provides methods that read an integer written as a JSON number or as a <c>"0x"</c> hex string.
/// </summary>
/// <remarks>
///     JSON has no hex literal, so a document writes a hex value as a string such as <c>"0x4D0"</c> or <c>"-0x10"</c>.
///     The prefix and the digits can be in either case. A hex value past the range fails instead of wrapping around to
///     a negative number, as a number past the range does.
/// </remarks>
public static class HexNumber
{
    /// <summary>
    ///     Converts the text of a whole number or of a <c>"0x"</c> hex string to the integer it stands for, as a text
    ///     value of <see cref="OptionsSource.Text"/> for an integer option is read.
    /// </summary>
    /// <param name="text">The text to convert, such as <c>1232</c>, <c>0x4D0</c> or <c>-0x10</c>.</param>
    /// <param name="value">
    ///     When this method returns, the integer that <paramref name="text"/> stands for, if the conversion succeeded;
    ///     otherwise, 0.
    /// </param>
    /// <returns>
    ///     <see langword="true"/> if <paramref name="text"/> is a JSON number with a whole value, such as <c>16</c> or
    ///     <c>1.6e1</c>, or a hex string, within the range of <see cref="long"/>; otherwise, <see langword="false"/>,
    ///     also when <paramref name="text"/> is <see langword="null"/>.
    /// </returns>
    public static bool TryParse(
        string? text,
        out long value)
    {
        return ToInt64(TryRead(text, isSigned: true, out var number), number, out value);
    }

    /// <summary>
    ///     Converts the text of a whole number or of a <c>"0x"</c> hex string to the unsigned integer it stands for, as
    ///     a text value of <see cref="OptionsSource.Text"/> for an unsigned option is read.
    /// </summary>
    /// <param name="text">The text to convert, such as <c>1232</c> or <c>0xFFFFFFFFFFFFFFFF</c>.</param>
    /// <param name="value">
    ///     When this method returns, the integer that <paramref name="text"/> stands for, if the conversion succeeded;
    ///     otherwise, 0.
    /// </param>
    /// <returns>
    ///     <see langword="true"/> if <paramref name="text"/> is a JSON number with a whole value, such as <c>16</c>,
    ///     <c>-0</c> or <c>1.6e1</c>, or a hex string without a minus sign, within the range of <see cref="ulong"/>;
    ///     otherwise, <see langword="false"/>, also when <paramref name="text"/> is <see langword="null"/>.
    /// </returns>
    public static bool TryParse(
        string? text,
        out ulong value)
    {
        return ToUInt64(TryRead(text, isSigned: false, out var number), number, out value);
    }

    /// <summary>
    ///     Converts a JSON number or a <c>"0x"</c> hex string to the integer it stands for.
    /// </summary>
    /// <param name="element">The element to convert.</param>
    /// <param name="value">
    ///     When this method returns, the integer that <paramref name="element"/> stands for, if the conversion
    ///     succeeded; otherwise, 0.
    /// </param>
    /// <returns>
    ///     <see langword="true"/> if <paramref name="element"/> is a number with a whole value, such as <c>16</c> or
    ///     <c>1.6e1</c>, or a hex string, within the range of <see cref="long"/>; otherwise, <see langword="false"/>.
    /// </returns>
    public static bool TryParse(
        JsonElement element,
        out long value)
    {
        return ToInt64(TryRead(element, isSigned: true, out var number), number, out value);
    }

    /// <summary>
    ///     Converts a JSON number or a <c>"0x"</c> hex string to the unsigned integer it stands for.
    /// </summary>
    /// <param name="element">The element to convert.</param>
    /// <param name="value">
    ///     When this method returns, the integer that <paramref name="element"/> stands for, if the conversion
    ///     succeeded; otherwise, 0.
    /// </param>
    /// <returns>
    ///     <see langword="true"/> if <paramref name="element"/> is a number with a whole value, such as <c>16</c> or
    ///     <c>-0</c>, or a hex string without a minus sign, within the range of <see cref="ulong"/>; otherwise,
    ///     <see langword="false"/>.
    /// </returns>
    public static bool TryParse(
        JsonElement element,
        out ulong value)
    {
        return ToUInt64(TryRead(element, isSigned: false, out var number), number, out value);
    }

    // A string with an escape of an unpaired surrogate can't be decoded, so it's no hex string either.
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

        var unsigned = text.StartsWith('-', StringComparison.Ordinal) ? text.AsSpan(1) : text.AsSpan();

        return unsigned.StartsWith("0x".AsSpan(), StringComparison.OrdinalIgnoreCase)
            ? TryReadHex(text, isSigned, out number)
            : WholeNumber.TryReadNumber(text.AsSpan(), out number) == WholeNumberStatus.Ok;
    }

    // A hex string with a minus sign doesn't read as an unsigned value, also -0x0, as for an unsigned option.
    private static bool TryReadHex(
        string? text,
        bool isSigned,
        out WholeNumber number)
    {
        number = default;
        return text is not null && WholeNumber.TryReadHex(text.AsSpan(), out number) == WholeNumberStatus.Ok && (isSigned || !number.IsNegative);
    }
}
