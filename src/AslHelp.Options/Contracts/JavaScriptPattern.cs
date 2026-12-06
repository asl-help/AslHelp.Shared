using System;
using System.Text;

namespace AslHelp.Options.Contracts;

/// <summary>
///     Reads the pattern of a <c>[RegularExpression]</c> the way a JSON Schema validator reads it, as a JavaScript
///     regular expression, and rewrites it for .NET with
///     <see cref="System.Text.RegularExpressions.RegexOptions.ECMAScript"/>.
/// </summary>
/// <remarks>
///     With that option, <c>\d</c> and <c>\w</c> only take ASCII characters, as in JavaScript. <c>\s</c>, <c>\S</c>,
///     <c>.</c> and <c>$</c> take other characters than in JavaScript, so they're rewritten to the characters they take
///     in JavaScript. A construct that 1 of the 2 reads differently or doesn't read at all can't be rewritten that way,
///     so building the contract throws for the pattern.
/// </remarks>
internal static class JavaScriptPattern
{
    // The characters of \s in JavaScript: its white space and its line terminators.
    private const string WhiteSpace = @"\t\n\v\f\r    -     　﻿";

    // The characters `.` doesn't take in JavaScript, which are its line terminators.
    private const string LineTerminators = @"\n\r  ";

    /// <summary>
    ///     Returns the first construct of the pattern that .NET and JavaScript read differently, or
    ///     <see langword="null"/>.
    /// </summary>
    /// <remarks>
    ///     The constructs are inline options and other groups that start with <c>(?</c> apart from non-capturing
    ///     groups, lookarounds and named groups, a group name that isn't a plain name, such as a balancing group, the
    ///     escapes <c>\p</c>, <c>\P</c>, <c>\A</c>, <c>\Z</c>, <c>\z</c>, <c>\G</c>, <c>\a</c> and <c>\e</c>, class
    ///     subtraction, an empty class and <c>\S</c> inside a class.
    /// </remarks>
    public static string? FindDotNetOnly(string pattern)
    {
        return Scan(pattern, output: null);
    }

    /// <summary>
    ///     Returns the pattern with <c>\s</c>, <c>\S</c>, <c>.</c> and <c>$</c> rewritten to the characters they take in
    ///     JavaScript.
    /// </summary>
    /// <remarks>
    ///     <see cref="FindDotNetOnly"/> has to return <see langword="null"/> for the pattern.
    /// </remarks>
    public static string ToDotNet(string pattern)
    {
        StringBuilder output = new(pattern.Length + 32);
        _ = Scan(pattern, output);

        return output.ToString();
    }

    // Enumerates the pattern once, writes the rewritten pattern when there's an output, and returns the first construct
    // that can't be rewritten.
    private static string? Scan(
        string pattern,
        StringBuilder? output)
    {
        bool isInClass = false;

        for (int i = 0; i < pattern.Length; i++)
        {
            char c = pattern[i];
            char next = i + 1 < pattern.Length ? pattern[i + 1] : '\0';

            if (c == '\\' && i + 1 < pattern.Length)
            {
                switch (next)
                {
                    case 'p' or 'P' or 'A' or 'Z' or 'z' or 'G' or 'a' or 'e':
                    {
                        return pattern.Substring(i, 2);
                    }
                    case 'S' when isInClass:
                    {
                        return "[\\S";
                    }
                    case 's':
                    {
                        _ = output?.Append(isInClass ? WhiteSpace : "[" + WhiteSpace + "]");
                        break;
                    }
                    case 'S':
                    {
                        _ = output?.Append("[^" + WhiteSpace + "]");
                        break;
                    }
                    default:
                    {
                        _ = output?.Append(c).Append(next);
                        break;
                    }
                }

                i++;
                continue;
            }

            if (isInClass)
            {
                // .NET reads `-[` as the start of a class it subtracts, JavaScript as a dash and a bracket.
                if (c == '-' && next == '[')
                {
                    return "-[";
                }

                isInClass = c != ']';
                _ = output?.Append(c);
                continue;
            }

            switch (c)
            {
                case '[':
                {
                    int first = next == '^' ? i + 2 : i + 1;

                    // JavaScript reads `[]` as a class without characters, .NET as the start of a class with `]`.
                    if (first < pattern.Length && pattern[first] == ']')
                    {
                        return pattern.Substring(i, first - i + 1);
                    }

                    isInClass = true;
                    _ = output?.Append(pattern, i, first - i);
                    i = first - 1;
                    break;
                }
                case '.':
                {
                    _ = output?.Append("[^" + LineTerminators + "]");
                    break;
                }
                case '$':
                {
                    // .NET also matches `$` before a line feed at the end.
                    _ = output?.Append("\\z");
                    break;
                }
                case '(' when next == '?':
                {
                    if (FindGroupConstruct(pattern, i) is { } construct)
                    {
                        return construct;
                    }

                    _ = output?.Append(c);
                    break;
                }
                default:
                {
                    _ = output?.Append(c);
                    break;
                }
            }
        }

        return null;
    }

    // Returns the start of a group that begins with `(?` at the index when JavaScript doesn't read it the same way, or
    // null for a non-capturing group, a lookaround or a group with a plain name.
    private static string? FindGroupConstruct(
        string pattern,
        int start)
    {
        char kind = start + 2 < pattern.Length ? pattern[start + 2] : '\0';

        if (kind is ':' or '=' or '!')
        {
            return null;
        }

        if (kind != '<')
        {
            return pattern.Substring(start, Math.Min(3, pattern.Length - start));
        }

        int nameStart = start + 3;

        if (nameStart < pattern.Length && pattern[nameStart] is '=' or '!')
        {
            return null;
        }

        int end = pattern.IndexOf('>', nameStart, StringComparison.Ordinal);
        string name = end < 0 ? pattern[nameStart..] : pattern[nameStart..end];

        return IsPlainName(name) ? null : "(?<" + name;
    }

    // A name that both read as a group name: a letter or an underscore, then letters, digits and underscores.
    private static bool IsPlainName(string name)
    {
        if (name.Length == 0 || !(IsLetter(name[0]) || name[0] == '_'))
        {
            return false;
        }

        foreach (char c in name)
        {
            if (!(IsLetter(c) || c is '_' or (>= '0' and <= '9')))
            {
                return false;
            }
        }

        return true;
    }

    private static bool IsLetter(char c)
    {
        return c is (>= 'a' and <= 'z') or (>= 'A' and <= 'Z');
    }
}
