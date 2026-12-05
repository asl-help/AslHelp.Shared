using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace AslHelp.Options.Reading;

/// <summary>
///     The path of a value as errors write it, such as <c>versions[0].hash</c> or <c>settings["C:\\Games"]</c>.
/// </summary>
/// <remarks>
///     A plain key is written after a dot. Every other key, and a key made only of digits, is written in brackets as a
///     JSON string, so <c>ports[80]</c> is always a list index and <c>ports["80"]</c> always a dictionary key.
/// </remarks>
internal sealed class OptionsPath
{
    private readonly string? _key;
    private readonly int _index;
    private string? _text;

    private OptionsPath(
        OptionsPath? parent,
        string? key,
        int index)
    {
        Parent = parent;
        _key = key;
        _index = index;
    }

    public static OptionsPath Document { get; } = new(null, null, -1);

    public OptionsPath? Parent { get; }

    public OptionsPath Append(string key)
    {
        return new(this, key, -1);
    }

    public OptionsPath Append(int index)
    {
        return new(this, null, index);
    }

    /// <summary>
    ///     Returns the path of the value at <paramref name="relative"/> inside the value at this path.
    /// </summary>
    public OptionsPath Append(OptionsPath relative)
    {
        if (relative.Parent is null)
        {
            return this;
        }

        var parent = Append(relative.Parent);
        return relative._key is null ? parent.Append(relative._index) : parent.Append(relative._key);
    }

    /// <summary>
    ///     Returns the path of the value at <paramref name="relative"/> inside the list at this path, when the first index
    ///     of <paramref name="relative"/> counts from <paramref name="firstIndex"/> of the list.
    /// </summary>
    public OptionsPath Append(
        OptionsPath relative,
        int firstIndex)
    {
        if (relative.Parent is null)
        {
            return this;
        }

        if (relative.Parent.Parent is null)
        {
            return Append(firstIndex + relative._index);
        }

        var parent = Append(relative.Parent, firstIndex);
        return relative._key is null ? parent.Append(relative._index) : parent.Append(relative._key);
    }

    public override string ToString()
    {
        return _text ??= Build();
    }

    private string Build()
    {
        List<OptionsPath> segments = [];

        for (var segment = this; segment.Parent is not null; segment = segment.Parent)
        {
            segments.Add(segment);
        }

        StringBuilder builder = new();

        for (int i = segments.Count - 1; i >= 0; i--)
        {
            var segment = segments[i];

            if (segment._key is null)
            {
                builder.Append('[').Append(segment._index.ToString(CultureInfo.InvariantCulture)).Append(']');
            }
            else if (IsPlain(segment._key))
            {
                builder.Append(builder.Length == 0 ? "" : ".").Append(segment._key);
            }
            else
            {
                builder.Append('[');
                AppendJsonString(builder, segment._key);
                builder.Append(']');
            }
        }

        return builder.ToString();
    }

    private static bool IsPlain(string key)
    {
        bool hasNonDigit = false;

        foreach (char c in key)
        {
            if (c is '.' or '[' or ']' or ':' or '"' or '\\' || char.IsWhiteSpace(c) || char.IsControl(c))
            {
                return false;
            }

            hasNonDigit |= c is < '0' or > '9';
        }

        return hasNonDigit;
    }

    private static void AppendJsonString(
        StringBuilder builder,
        string text)
    {
        builder.Append('"');

        foreach (char c in text)
        {
            _ = c switch
            {
                '"' => builder.Append("\\\""),
                '\\' => builder.Append("\\\\"),
                '\n' => builder.Append("\\n"),
                '\r' => builder.Append("\\r"),
                '\t' => builder.Append("\\t"),
                < ' ' => builder.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture)),
                _ => builder.Append(c),
            };
        }

        builder.Append('"');
    }
}

/// <summary>
///     Which token of a physical place an error points at.
/// </summary>
internal enum PlaceToken
{
    Key,
    Value,
    Container,
}

/// <summary>
///     Where a value sits in the source as written: the ordinal of each property or item from the root.
/// </summary>
/// <remarks>
///     A colon key stays one property here, so the position of an error points at the key in the file. Ordinals
///     distinguish two equal keys of one object, which a key name couldn't.
/// </remarks>
internal sealed class SourcePlace : IEquatable<SourcePlace>
{
    private SourcePlace(
        SourcePlace? parent,
        int ordinal)
    {
        Parent = parent;
        Ordinal = ordinal;
        Depth = parent is null ? 0 : parent.Depth + 1;
    }

    public static SourcePlace Document { get; } = new(null, -1);

    public int Depth { get; }

    public int Ordinal { get; }

    public SourcePlace? Parent { get; }

    public SourcePlace Child(int ordinal)
    {
        return new(this, ordinal);
    }

    /// <summary>
    ///     Returns the ordinals from the root and a last number for the token, which compare in the order the tokens
    ///     are written.
    /// </summary>
    /// <remarks>
    ///     A key comes before its value, and a value before the values inside it. The container comes after them,
    ///     because an error there is about the object or list as a whole, which the pass reports once it has checked
    ///     the values inside.
    /// </remarks>
    public int[] DocumentOrder(PlaceToken token)
    {
        int[] ordinals = new int[Depth + 1];

        ordinals[Depth] = token switch
        {
            PlaceToken.Key => -2,
            PlaceToken.Value => -1,
            _ => int.MaxValue,
        };

        for (var place = this; place.Parent is not null; place = place.Parent)
        {
            ordinals[place.Depth - 1] = place.Ordinal;
        }

        return ordinals;
    }

    public bool Equals(SourcePlace? other)
    {
        if (other is null || other.Depth != Depth)
        {
            return false;
        }

        for (SourcePlace? left = this, right = other; left is not null; left = left.Parent, right = right!.Parent)
        {
            if (left.Ordinal != right!.Ordinal)
            {
                return false;
            }
        }

        return true;
    }

    public override bool Equals(object? obj)
    {
        return Equals(obj as SourcePlace);
    }

    public override int GetHashCode()
    {
        int hash = 17;

        for (var place = this; place is not null; place = place.Parent)
        {
            hash = unchecked((hash * 31) + place.Ordinal);
        }

        return hash;
    }
}

/// <summary>
///     Translates the path of a <see cref="System.Text.Json.JsonException"/>, such as <c>$.a['b'][0]</c>, to the grammar
///     of <see cref="OptionsPath"/>.
/// </summary>
/// <remarks>
///     It's only used for an exception of a bind, which the pass is meant to rule out.
/// </remarks>
internal static class StjPath
{
    public static OptionsPath Translate(string? path)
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
}
