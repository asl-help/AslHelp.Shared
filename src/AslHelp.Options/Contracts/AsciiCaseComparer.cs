using System;
using System.Collections.Generic;

namespace AslHelp.Options.Contracts;

/// <summary>
///     Compares text without regard to the case of ASCII letters.
/// </summary>
internal sealed class AsciiCaseComparer : IEqualityComparer<string>
{
    public static AsciiCaseComparer Instance { get; } = new();

    public bool Equals(
        string? x,
        string? y)
    {
        if (x is null || y is null)
        {
            return ReferenceEquals(x, y);
        }

        if (x.Length != y.Length)
        {
            return false;
        }

        for (int i = 0; i < x.Length; i++)
        {
            if (ToLower(x[i]) != ToLower(y[i]))
            {
                return false;
            }
        }

        return true;
    }

    public int GetHashCode(string obj)
    {
        ArgumentNullException.ThrowIfNull(obj);

        int hash = 17;

        foreach (char c in obj)
        {
            hash = unchecked((hash * 31) + ToLower(c));
        }

        return hash;
    }

    public static char ToLower(char c)
    {
        // Folds only ASCII letters, so a name matches the same spellings in every culture and on every framework.
        return c is >= 'A' and <= 'Z' ? (char)(c | 0x20) : c;
    }
}
