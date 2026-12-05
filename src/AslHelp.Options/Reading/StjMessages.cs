using System;
using System.Text.Json;

namespace AslHelp.Options.Reading;

/// <summary>
///     Reads the texts System.Text.Json writes for a <see cref="JsonException"/>.
/// </summary>
/// <remarks>
///     System.Text.Json ends its own texts with the position, such as
///     <c> Path: $.a | LineNumber: 0 | BytePositionInLine: 9.</c>, which a message of a converter's author doesn't have.
/// </remarks>
internal static class StjMessages
{
    private const string LineNumberPart = " LineNumber: ";
    private const string BytePositionPart = " | BytePositionInLine: ";
    private const string PathPart = " Path: ";

    public static bool IsStjText(string message)
    {
        int lineNumber = message.LastIndexOf(LineNumberPart, StringComparison.Ordinal);

        return lineNumber > 0
            && message.EndsWith('.', StringComparison.Ordinal)
            && message.IndexOf(BytePositionPart, lineNumber, StringComparison.Ordinal) > 0
            && message.LastIndexOf(PathPart, lineNumber, StringComparison.Ordinal) >= 0;
    }

    /// <summary>
    ///     Returns the text without the path and position that STJ appends to it.
    /// </summary>
    public static string WithoutPosition(string message)
    {
        int lineNumber = message.LastIndexOf(LineNumberPart, StringComparison.Ordinal);

        if (lineNumber < 0 || message.IndexOf(BytePositionPart, lineNumber, StringComparison.Ordinal) < 0)
        {
            return message;
        }

        string text = message[..lineNumber].TrimEnd(' ', '|');
        int path = text.LastIndexOf(PathPart, StringComparison.Ordinal);

        return (path >= 0 ? text[..path] : text).TrimEnd(' ', '|');
    }
}
