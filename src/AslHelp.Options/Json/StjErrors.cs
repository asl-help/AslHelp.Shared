using AslHelp.Options.Errors;
using AslHelp.Options.Reading;
using System;
using System.Globalization;
using System.Text.Json;

namespace AslHelp.Options.Json;

/// <summary>
///     Reads the messages and paths of a <see cref="JsonException"/>.
/// </summary>
internal static class StjErrors
{
    // The parts of the position that System.Text.Json appends, such as ` Path: $.a | LineNumber: 0 | BytePositionInLine: 9.`
    private const string BytePositionPart = " | BytePositionInLine: ";
    private const string LineNumberPart = " LineNumber: ";
    private const string PathPart = " Path: ";

    /// <summary>
    ///     Determines whether System.Text.Json wrote the message, which then ends with the position.
    /// </summary>
    public static bool IsFromSerializer(string message)
    {
        int lineNumber = message.LastIndexOf(LineNumberPart, StringComparison.Ordinal);

        return lineNumber > 0
            && message.EndsWith('.', StringComparison.Ordinal)
            && message.IndexOf(BytePositionPart, lineNumber, StringComparison.Ordinal) > 0
            && message.LastIndexOf(PathPart, lineNumber, StringComparison.Ordinal) >= 0;
    }

    public static OptionsError ToError(
        JsonException exception,
        OptionsPath path)
    {
        string message = exception.Message;

        return OptionsError.InvalidValue(path.Append(TranslatePath(exception.Path)).ToString(), IsFromSerializer(message) ? null : message);
    }

    /// <summary>
    ///     Translates a path such as <c>$.a['b'][0]</c>, or returns <see cref="OptionsPath.Document"/> when it doesn't
    ///     parse.
    /// </summary>
    public static OptionsPath TranslatePath(string? path)
    {
        if (path is null || !path.StartsWith('$', StringComparison.Ordinal))
        {
            return OptionsPath.Document;
        }

        var result = OptionsPath.Document;
        int position = 1;

        while (position < path.Length)
        {
            if (path[position] == '.')
            {
                int end = position + 1;

                while (end < path.Length && path[end] is not ('.' or '['))
                {
                    end++;
                }

                result = result.Append(path[(position + 1)..end]);
                position = end;
            }
            else if (path[position] == '[' && path.IndexOf(']', position, StringComparison.Ordinal) is var close and > 0)
            {
                string inner = path[(position + 1)..close];

                if (inner.StartsWith('\'', StringComparison.Ordinal))
                {
                    // Ends the key at `']`, because .NET escapes a quote inside it and .NET Framework doesn't.
                    close = path.IndexOf("']", position, StringComparison.Ordinal);

                    if (close < 0)
                    {
                        return OptionsPath.Document;
                    }

                    result = result.Append(path[(position + 2)..close].Replace("\\'", "'", StringComparison.Ordinal));
                    position = close + 2;
                }
                else if (int.TryParse(inner, NumberStyles.None, CultureInfo.InvariantCulture, out int index))
                {
                    result = result.Append(index);
                    position = close + 1;
                }
                else
                {
                    return OptionsPath.Document;
                }
            }
            else
            {
                return OptionsPath.Document;
            }
        }

        return result;
    }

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
