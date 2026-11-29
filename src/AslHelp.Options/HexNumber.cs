using AslHelp.Options.Reading;
using System;
using System.Text.Json;

namespace AslHelp.Options;

/// <summary>
///     Provides methods that read an integer written as a JSON number or as a <c>"0x"</c> hex string.
/// </summary>
/// <remarks>
///     JSON has no hex literal, so a document writes a hex value as a string such as <c>"0x4D0"</c> or <c>"-0x10"</c>.
///     The prefix has to be lowercase, while the digits can be in either case. A hex value takes the same range as a
///     number, so a value past the range fails instead of wrapping around to a negative number.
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
        if (text is null)
        {
            value = 0;
            return false;
        }

        var span = text.AsSpan();
        bool isHex = span.StartsWith("0x".AsSpan(), StringComparison.Ordinal) || span.StartsWith("-0x".AsSpan(), StringComparison.Ordinal);

        return isHex ? TryParseHex(text, out value) : TryParseNumber(span, out value);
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
        switch (element.ValueKind)
        {
            case JsonValueKind.Number:
            {
                return TryParseNumber(element.GetRawText().AsSpan(), out value);
            }
            case JsonValueKind.String:
            {
                return TryParseHex(ReadString(element), out value);
            }
            default:
            {
                value = 0;
                return false;
            }
        }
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

    private static bool TryParseHex(
        string? text,
        out long value)
    {
        WholeNumber number = default;
        return Finish(text is not null && WholeNumber.TryReadHex(text.AsSpan(), out number) == WholeNumberStatus.Ok, number, out value);
    }

    private static bool TryParseNumber(
        ReadOnlySpan<char> text,
        out long value)
    {
        return Finish(WholeNumber.TryReadNumber(text, out var number) == WholeNumberStatus.Ok, number, out value);
    }

    private static bool Finish(
        bool isRead,
        WholeNumber number,
        out long value)
    {
        bool fits = isRead && number.IsBetween(long.MinValue, long.MaxValue);
        value = fits ? number.ToInt64() : 0;

        return fits;
    }
}
