using AslHelp.Options.Errors;
using AslHelp.Options.Reading;
using System;
using System.Globalization;
using System.Text.Json;

namespace AslHelp.Options.Json;

/// <summary>
///     Reads the messages and paths of a <see cref="JsonException"/> and turns them into options errors.
/// </summary>
/// <remarks>
///     System.Text.Json ends its own messages with the position, such as
///     <c> Path: $.a | LineNumber: 0 | BytePositionInLine: 9.</c>, which a message of a converter's author doesn't have.
/// </remarks>
internal static class StjErrors
{
    private const string BytePositionPart = " | BytePositionInLine: ";
    private const string LineNumberPart = " LineNumber: ";
    private const string PathPart = " Path: ";

    /// <summary>
    ///     Returns whether System.Text.Json wrote the message, which it ends with the path and the position.
    /// </summary>
    public static bool IsFromSerializer(string message)
    {
        int lineNumber = message.LastIndexOf(LineNumberPart, StringComparison.Ordinal);

        return lineNumber > 0
            && message.EndsWith('.', StringComparison.Ordinal)
            && message.IndexOf(BytePositionPart, lineNumber, StringComparison.Ordinal) > 0
            && message.LastIndexOf(PathPart, lineNumber, StringComparison.Ordinal) >= 0;
    }

    /// <summary>
    ///     Turns a bind exception into an options error.
    /// </summary>
    /// <param name="exception">The exception the bind threw.</param>
    /// <param name="path">The path of the value the bind read.</param>
    /// <returns>
    ///     An <see cref="OptionsErrorKind.InvalidValue"/> error at the path of the exception inside the value, with the
    ///     message of a converter's author as its reason, or without a reason for a message of System.Text.Json.
    /// </returns>
    public static OptionsError ToError(
        JsonException exception,
        OptionsPath path)
    {
        string message = exception.Message;

        return OptionsError.InvalidValue(path.Append(TranslatePath(exception.Path)).ToString(), IsFromSerializer(message) ? null : message);
    }

    /// <summary>
    ///     Translates the path of a <see cref="JsonException"/>, such as <c>$.a['b'][0]</c>, to the grammar of
    ///     <see cref="OptionsPath"/>.
    /// </summary>
    /// <returns>
    ///     The path, or <see cref="OptionsPath.Document"/> for a path that doesn't parse.
    /// </returns>
    /// <remarks>
    ///     It's only used for an exception of a bind, which the pass is meant to rule out.
    /// </remarks>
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
                    // STJ quotes a key with ['…'], and .NET escapes a quote inside it while .NET Framework doesn't, so
                    // the key runs to the last "']" before the next segment.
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

    /// <summary>
    ///     Returns the message without the path and position that System.Text.Json appends to it.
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
