using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json;

namespace AslHelp.Options.Reading;

/// <summary>
///     Finds the line and column of physical places in JSON text, with one reader pass over the bytes.
/// </summary>
/// <remarks>
///     It only runs for a read that failed. A line ends at a line feed, so a carriage return before it doesn't count,
///     and a file with either line ending gives the same numbers. A column counts UTF-16 units from 1.
/// </remarks>
internal static class SourcePositions
{
    /// <summary>
    ///     Returns the line and column of each place that the text has.
    /// </summary>
    /// <param name="utf8">The text of a source that parsed.</param>
    /// <param name="wanted">The places to find.</param>
    /// <param name="readerOptions">The options the text parsed with.</param>
    public static Dictionary<(SourcePlace Place, PlaceToken Token), (int Line, int Column)> Find(
        ReadOnlySpan<byte> utf8,
        IReadOnlyCollection<(SourcePlace Place, PlaceToken Token)> wanted,
        JsonReaderOptions readerOptions)
    {
        Dictionary<(SourcePlace, PlaceToken), (int, int)> found = [];
        HashSet<(SourcePlace, PlaceToken)> remaining = [.. wanted];

        Utf8JsonReader reader = new(utf8, readerOptions);
        LineCounter counter = new(utf8);
        Stack<(SourcePlace Place, int NextOrdinal)> containers = [];
        var pending = SourcePlace.Document;

        // The tokens come in order, so the counter only moves forward, and the whole pass stays linear.
        void note(SourcePlace place, PlaceToken token, ref Utf8JsonReader at, ref LineCounter lines)
        {
            if (remaining.Remove((place, token)))
            {
                found[(place, token)] = lines.MoveTo((int)at.TokenStartIndex);
            }
        }

        while (remaining.Count > 0 && reader.Read())
        {
            if (reader.TokenType is JsonTokenType.EndObject or JsonTokenType.EndArray)
            {
                containers.Pop();
                continue;
            }

            if (reader.TokenType == JsonTokenType.PropertyName)
            {
                var (parent, ordinal) = containers.Pop();
                containers.Push((parent, ordinal + 1));

                pending = parent.Child(ordinal);
                note(pending, PlaceToken.Key, ref reader, ref counter);
                continue;
            }

            if (pending is null)
            {
                var (parent, ordinal) = containers.Pop();
                containers.Push((parent, ordinal + 1));
                pending = parent.Child(ordinal);
            }

            note(pending, PlaceToken.Value, ref reader, ref counter);

            if (reader.TokenType is JsonTokenType.StartObject or JsonTokenType.StartArray)
            {
                note(pending, PlaceToken.Container, ref reader, ref counter);
                containers.Push((pending, 0));
            }

            pending = null;
        }

        return found;
    }

    /// <summary>
    ///     Returns the line and column of each wanted place, with 1 map per source.
    /// </summary>
    /// <param name="wanted">The places to find, each with the index of its source.</param>
    /// <param name="texts">The text of each source, or <see langword="null"/> for a source without positions.</param>
    /// <param name="readerOptions">The options the texts parsed with.</param>
    public static Dictionary<(SourcePlace Place, PlaceToken Token), (int Line, int Column)>[] FindEach(
        IEnumerable<(int Source, SourcePlace Place, PlaceToken Token)> wanted,
        byte[]?[] texts,
        JsonReaderOptions readerOptions)
    {
        var bySource = wanted.ToLookup(static place => place.Source, static place => (place.Place, place.Token));
        var positions = new Dictionary<(SourcePlace Place, PlaceToken Token), (int Line, int Column)>[texts.Length];

        for (int i = 0; i < texts.Length; i++)
        {
            positions[i] = texts[i] is { } utf8 ? Find(utf8, [.. bySource[i]], readerOptions) : [];
        }

        return positions;
    }

    /// <summary>
    ///     Converts the 0-based line and byte position of a <see cref="JsonException"/> to a line and column.
    /// </summary>
    public static (int Line, int Column) FromException(
        ReadOnlySpan<byte> utf8,
        long lineNumber,
        long bytePositionInLine)
    {
        int lineStart = 0;

        for (long line = 0; line < lineNumber && lineStart < utf8.Length; line++)
        {
            int next = utf8[lineStart..].IndexOf((byte)'\n');
            lineStart = next < 0 ? utf8.Length : lineStart + next + 1;
        }

        int end = (int)Math.Min(utf8.Length, lineStart + bytePositionInLine);
        return ((int)lineNumber + 1, CountUtf16(utf8[lineStart..end]) + 1);
    }

    /// <summary>
    ///     Returns the line and column of a byte offset.
    /// </summary>
    public static (int Line, int Column) ToLineAndColumn(
        ReadOnlySpan<byte> utf8,
        int offset)
    {
        return new LineCounter(utf8).MoveTo(offset);
    }

    internal static unsafe int CountUtf16(ReadOnlySpan<byte> utf8)
    {
        if (utf8.IsEmpty)
        {
            return 0;
        }

        fixed (byte* bytes = utf8)
        {
            return Encoding.UTF8.GetCharCount(bytes, utf8.Length);
        }
    }
}

/// <summary>
///     Converts byte offsets to lines and columns, counting only the bytes since the previous offset.
/// </summary>
internal ref struct LineCounter(ReadOnlySpan<byte> utf8)
{
    private readonly ReadOnlySpan<byte> _utf8 = utf8;
    private int _column = 1;
    private int _line = 1;
    private int _offset;

    /// <summary>
    ///     Returns the line and column of the offset, which is at or after the previous one in the common case.
    /// </summary>
    public (int Line, int Column) MoveTo(int offset)
    {
        offset = Math.Min(Math.Max(offset, 0), _utf8.Length);

        if (offset < _offset)
        {
            (_offset, _line, _column) = (0, 1, 1);
        }

        var passed = _utf8[_offset..offset];
        int lastBreak = passed.LastIndexOf((byte)'\n');

        if (lastBreak < 0)
        {
            _column += SourcePositions.CountUtf16(passed);
        }
        else
        {
            for (int i = 0; i <= lastBreak; i++)
            {
                if (passed[i] == (byte)'\n')
                {
                    _line++;
                }
            }

            _column = SourcePositions.CountUtf16(passed[(lastBreak + 1)..]) + 1;
        }

        _offset = offset;
        return (_line, _column);
    }
}
