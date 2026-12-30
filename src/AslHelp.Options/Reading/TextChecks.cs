using System;
using System.Collections.Generic;
using System.Text.Json;

namespace AslHelp.Options.Reading;

/// <summary>
///     Finds problems in JSON text before the check, because System.Text.Json only throws for some of them when it
///     decodes a string.
/// </summary>
internal static class TextChecks
{

    /// <summary>
    ///     Returns the offset of the first ill-formed UTF-8 sequence, or -1.
    /// </summary>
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

            // Limits the second byte by the first, because UTF-8 doesn't allow overlong forms or surrogates.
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

    public static bool HasUnpairedSurrogate(string text)
    {
        return FindUnpairedSurrogate(text) >= 0;
    }

    /// <summary>
    ///     Returns the index of the first unpaired surrogate, or -1.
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
    ///     Returns the offset and path of each string or key in valid JSON text that escapes an unpaired surrogate, or
    ///     <see langword="null"/> when there aren't any.
    /// </summary>
    public static List<(int Offset, OptionsPath Path)>? FindUnpairedSurrogates(ReadOnlySpan<byte> utf8)
    {
        // Returns early, because almost no document has a `\u` escape.
        if (utf8.IndexOf("\\u"u8) < 0)
        {
            return null;
        }

        List<(int Offset, OptionsPath Path)>? found = null;
        Stack<(OptionsPath Path, bool IsArray, int NextIndex)> containers = [];
        var path = OptionsPath.Document;
        // Allows everything, because an element from a caller may have parsed with other options than the settings.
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
                        // Uses the path of the object, because the key can't be decoded.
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
    ///     Returns the offset and path of the first object or array deeper than
    ///     <see cref="OptionsReaderSettings.MaxDepth"/>. Returns <see langword="null"/> when the text doesn't nest past
    ///     <paramref name="limit"/> levels before its first syntax error.
    /// </summary>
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
            // Returns `null`, because the syntax error comes before the limit.
        }

        return null;
    }

    private static bool HasUnpairedSurrogate(ref Utf8JsonReader reader)
    {
        if (!reader.ValueIsEscaped)
        {
            return false;
        }

        // Uses `ValueSpan`, because a reader over 1 span never has a `ValueSequence`.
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

    // Doesn't check the digits, because the reader already did.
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
