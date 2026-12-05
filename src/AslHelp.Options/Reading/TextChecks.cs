using System;
using System.Collections.Generic;
using System.Text.Json;

namespace AslHelp.Options.Reading;

/// <summary>
///     Finds what makes JSON text unreadable as text: bytes that aren't UTF-8, and escapes of unpaired surrogates.
/// </summary>
/// <remarks>
///     System.Text.Json only decodes a string when something reads it, and then throws for both. These checks run
///     before the pass, so the read reports them as syntax errors instead, the same way on every framework.
/// </remarks>
internal static class TextChecks
{

    /// <summary>
    ///     Returns the offset of the first byte that doesn't belong to a well-formed UTF-8 sequence, or -1.
    /// </summary>
    /// <remarks>
    ///     The Unicode standard defines the well-formed sequences, so an overlong form, an encoded surrogate and a code
    ///     point past U+10FFFF are invalid. The offset is where the ill-formed sequence starts.
    /// </remarks>
    public static int FindInvalidUtf8(ReadOnlySpan<byte> utf8)
    {
        int i = 0;

        while (i < utf8.Length)
        {
            byte first = utf8[i];

            if (first < 0x80)
            {
                i++;
                continue;
            }

            // The range of the second byte depends on the first, which rules out overlong forms and surrogates.
            (int length, byte low, byte high) = first switch
            {
                >= 0xC2 and <= 0xDF => (2, (byte)0x80, (byte)0xBF),
                0xE0 => (3, (byte)0xA0, (byte)0xBF),
                (>= 0xE1 and <= 0xEC) or 0xEE or 0xEF => (3, (byte)0x80, (byte)0xBF),
                0xED => (3, (byte)0x80, (byte)0x9F),
                0xF0 => (4, (byte)0x90, (byte)0xBF),
                >= 0xF1 and <= 0xF3 => (4, (byte)0x80, (byte)0xBF),
                0xF4 => (4, (byte)0x80, (byte)0x8F),
                _ => (0, (byte)0, (byte)0),
            };

            if (length == 0 || i + 1 >= utf8.Length || utf8[i + 1] < low || utf8[i + 1] > high)
            {
                return i;
            }

            for (int next = i + 2; next < i + length; next++)
            {
                if (next >= utf8.Length || utf8[next] is < 0x80 or > 0xBF)
                {
                    return i;
                }
            }

            i += length;
        }

        return -1;
    }

    /// <summary>
    ///     Returns whether a .NET string contains half of a surrogate pair, which doesn't have a UTF-8 form.
    /// </summary>
    public static bool HasUnpairedSurrogate(string text)
    {
        return FindUnpairedSurrogate(text) >= 0;
    }

    /// <summary>
    ///     Returns the index of the first half of a surrogate pair in a .NET string, or -1.
    /// </summary>
    public static int FindUnpairedSurrogate(string text)
    {
        for (int i = 0; i < text.Length; i++)
        {
            if (char.IsHighSurrogate(text[i]) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]))
            {
                i++;
            }
            else if (char.IsSurrogate(text[i]))
            {
                return i;
            }
        }

        return -1;
    }

    /// <summary>
    ///     Returns the start and path of each string or key that escapes an unpaired surrogate, or <see langword="null"/>
    ///     when there aren't any.
    /// </summary>
    /// <param name="utf8">The text, which has to be valid JSON.</param>
    /// <remarks>
    ///     A key that can't be decoded, and every value under it, takes the path of its object. The text is read with
    ///     comments, trailing commas and any depth, because it parsed already and an element from a caller may have
    ///     parsed with other options than the settings.
    /// </remarks>
    public static List<(int Offset, OptionsPath Path)>? FindUnpairedSurrogates(ReadOnlySpan<byte> utf8)
    {
        // Without a \u escape there's nothing to find, which is the case for almost every document.
        if (utf8.IndexOf("\\u"u8) < 0)
        {
            return null;
        }

        List<(int Offset, OptionsPath Path)>? found = null;
        Stack<(OptionsPath Path, bool IsArray, int NextIndex)> containers = [];
        var path = OptionsPath.Document;
        Utf8JsonReader reader = new(utf8, new JsonReaderOptions
        {
            AllowTrailingCommas = true,
            CommentHandling = JsonCommentHandling.Skip,
            MaxDepth = int.MaxValue,
        });

        while (reader.Read())
        {
            switch (reader.TokenType)
            {
                case JsonTokenType.PropertyName:
                {
                    var parent = containers.Peek().Path;

                    if (HasUnpairedSurrogate(ref reader))
                    {
                        (found ??= []).Add(((int)reader.TokenStartIndex, parent));
                        path = parent;
                    }
                    else
                    {
                        path = parent.Append(reader.GetString()!);
                    }

                    continue;
                }
                case JsonTokenType.EndObject or JsonTokenType.EndArray:
                {
                    _ = containers.Pop();
                    continue;
                }
            }

            if (containers.Count > 0 && containers.Peek() is { IsArray: true } array)
            {
                _ = containers.Pop();
                containers.Push(array with { NextIndex = array.NextIndex + 1 });
                path = array.Path.Append(array.NextIndex);
            }

            switch (reader.TokenType)
            {
                case JsonTokenType.StartObject or JsonTokenType.StartArray:
                {
                    containers.Push((path, reader.TokenType == JsonTokenType.StartArray, 0));
                    break;
                }
                case JsonTokenType.String when HasUnpairedSurrogate(ref reader):
                {
                    (found ??= []).Add(((int)reader.TokenStartIndex, path));
                    break;
                }
            }
        }

        return found;
    }

    /// <summary>
    ///     Returns the start and path of the first object or array that nests deeper than
    ///     <see cref="OptionsReaderSettings.MaxDepth"/> levels, when the text nests past <paramref name="limit"/> levels
    ///     before its first syntax error; otherwise, <see langword="null"/>.
    /// </summary>
    /// <param name="utf8">The text.</param>
    /// <param name="settings">The settings, whose comments and trailing commas the text is read with.</param>
    /// <param name="limit">The depth the text failed to parse at.</param>
    /// <remarks>
    ///     A parser with <paramref name="limit"/> as its maximum depth fails for such text, and the result separates
    ///     that failure from a syntax error. A comment or a trailing comma that the settings don't allow is a syntax
    ///     error too. The path is the path that the pass reports for a document that nests too deep. The reader stops at
    ///     the limit, so the time stays linear in the length of the text.
    /// </remarks>
    public static (int Offset, OptionsPath Path)? FindTooDeep(
        ReadOnlySpan<byte> utf8,
        OptionsReaderSettings settings,
        int limit)
    {
        (int Offset, OptionsPath Path)? first = null;
        Stack<(OptionsPath Path, bool IsArray, int NextIndex)> containers = [];
        var path = OptionsPath.Document;
        Utf8JsonReader reader = new(utf8, settings.ReaderOptions with { MaxDepth = limit + 1 });

        try
        {
            while (reader.Read())
            {
                switch (reader.TokenType)
                {
                    case JsonTokenType.PropertyName:
                    {
                        var parent = containers.Peek().Path;
                        path = HasUnpairedSurrogate(ref reader) ? parent : parent.Append(reader.GetString()!);
                        continue;
                    }
                    case JsonTokenType.EndObject or JsonTokenType.EndArray:
                    {
                        _ = containers.Pop();
                        continue;
                    }
                }

                if (containers.Count > 0 && containers.Peek() is { IsArray: true } array)
                {
                    _ = containers.Pop();
                    containers.Push(array with { NextIndex = array.NextIndex + 1 });
                    path = array.Path.Append(array.NextIndex);
                }

                if (reader.TokenType is not (JsonTokenType.StartObject or JsonTokenType.StartArray))
                {
                    continue;
                }

                if (containers.Count == settings.MaxDepth)
                {
                    first ??= ((int)reader.TokenStartIndex, path);
                }

                if (containers.Count == limit)
                {
                    return first;
                }

                containers.Push((path, reader.TokenType == JsonTokenType.StartArray, 0));
            }
        }
        catch (JsonException)
        {
            // A syntax error comes before the limit.
        }

        return null;
    }

    private static bool HasUnpairedSurrogate(ref Utf8JsonReader reader)
    {
        if (!reader.ValueIsEscaped)
        {
            return false;
        }

        // The reader reads from one span, so the value is never a sequence.
        var escaped = reader.ValueSpan;

        for (int i = 0; i < escaped.Length; i++)
        {
            if (escaped[i] != (byte)'\\')
            {
                continue;
            }

            i++;

            if (escaped[i] != (byte)'u')
            {
                continue;
            }

            int unit = ReadHex(escaped.Slice(i + 1, 4));
            i += 4;

            if (unit is >= 0xDC00 and <= 0xDFFF)
            {
                return true;
            }

            if (unit is >= 0xD800 and <= 0xDBFF)
            {
                bool lowFollows = i + 6 < escaped.Length
                    && escaped[i + 1] == (byte)'\\'
                    && escaped[i + 2] == (byte)'u'
                    && ReadHex(escaped.Slice(i + 3, 4)) is >= 0xDC00 and <= 0xDFFF;

                if (!lowFollows)
                {
                    return true;
                }

                i += 6;
            }
        }

        return false;
    }

    // The reader has checked that each \u escape has 4 hex digits.
    private static int ReadHex(ReadOnlySpan<byte> digits)
    {
        int value = 0;

        foreach (byte digit in digits)
        {
            value = (value << 4) | digit switch
            {
                >= (byte)'0' and <= (byte)'9' => digit - '0',
                >= (byte)'a' and <= (byte)'f' => digit - 'a' + 10,
                _ => digit - 'A' + 10,
            };
        }

        return value;
    }
}
