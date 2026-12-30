using System;
using System.Text;

namespace AslHelp.Options.Contracts;

/// <summary>
///     Rewrites a pattern so that .NET with <see cref="System.Text.RegularExpressions.RegexOptions.ECMAScript"/>
///     matches it like a JSON Schema validator, which reads it as a JavaScript regular expression.
/// </summary>
internal static class JavaScriptPattern
{
    // The characters that `\s` takes in ECMA-262.
    private const string WhiteSpace = @"\t\n\v\f\r    -     　﻿";

    // The line terminators of ECMA-262, which `.` doesn't take.
    private const string LineTerminators = @"\n\r  ";

    /// <summary>
    ///     Returns the first construct that can't be rewritten, such as <c>\p</c>, or <see langword="null"/>.
    /// </summary>
    public static string? FindDotNetOnly(string pattern)
    {
        return Scan(pattern, output: null);
    }

    /// <summary>
    ///     Rewrites a pattern for which <see cref="FindDotNetOnly"/> returns <see langword="null"/>.
    /// </summary>
    public static string ToDotNet(string pattern)
    {
        StringBuilder output = new(pattern.Length + 32);
        _ = Scan(pattern, output);

        return output.ToString();
    }

    // Returns the first construct that can't be rewritten, and writes the rewritten pattern if there is an output.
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
                // Stops at `-[`, because .NET reads it as the start of a class to subtract and JavaScript as a dash and a bracket.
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

                    // Stops at an empty class, because .NET reads its `]` as the first character of the class.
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
                    // Rewrites `$`, because .NET also matches it before a line feed at the end.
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

    // Returns the start of a group that JavaScript doesn't read the same way, or `null`.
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

    // Takes only names that .NET and JavaScript both read.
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
