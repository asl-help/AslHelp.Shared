using System;
using System.Collections.Concurrent;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace AslHelp.Options;

/// <summary>
///     Specifies that a string option must match a regular expression.
/// </summary>
/// <remarks>
///     The expression is written into the schema as <c>pattern</c>, which follows ECMAScript, so the validator matches
///     it the same way: <c>\d</c> and <c>\w</c> take ASCII characters only, and <c>$</c> matches only at the end of the
///     value, never before a final line break. A match that runs longer than one second fails like a value that doesn't
///     match.
/// </remarks>
[AttributeUsage(AttributeTargets.Property | AttributeTargets.Field, AllowMultiple = false, Inherited = false)]
public sealed class PatternAttribute : OptionValidationAttribute
{
    private static readonly TimeSpan _matchTimeout = TimeSpan.FromSeconds(1);

    // Holds one expression per pattern, because the reflection API creates a new attribute every time it's asked.
    private static readonly ConcurrentDictionary<string, Regex> _regexes = new(StringComparer.Ordinal);

    private readonly Regex _regex;

    /// <summary>
    ///     Initializes a new instance of the <see cref="PatternAttribute"/> class.
    /// </summary>
    /// <param name="pattern">The regular expression, such as <c>^[0-9a-fA-F]{64}$</c> for a SHA-256 hash.</param>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="pattern"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="ArgumentException">
    ///     <paramref name="pattern"/> isn't a valid regular expression.
    /// </exception>
    public PatternAttribute(string pattern)
    {
        ArgumentNullException.ThrowIfNull(pattern);

        Pattern = pattern;
        _regex = _regexes.GetOrAdd(pattern, static pattern => CreateRegex(pattern));
    }

    /// <summary>
    ///     Gets the regular expression a value must match.
    /// </summary>
    public string Pattern { get; }

    /// <inheritdoc/>
    public override void Validate(object value, string origin, string path)
    {
        ArgumentNullException.ThrowIfNull(value);

        string text = value.ToString() ?? "";

        if (!IsMatch(text))
        {
            throw new JsonException(SR.FormatPatternMismatch(origin, path, text, Pattern));
        }
    }

    /// <inheritdoc/>
    public override void WriteSchema(JsonObject schema)
    {
        ArgumentNullException.ThrowIfNull(schema);

        schema["pattern"] = Pattern;
    }

    private static Regex CreateRegex(string pattern)
    {
        try
        {
            return new(AnchorAtEnd(pattern), RegexOptions.ECMAScript, _matchTimeout);
        }
        catch (ArgumentException e)
        {
            throw new ArgumentException(SR.FormatPatternInvalid(pattern, e.Message), nameof(pattern), e);
        }
    }

    // Rewrites each `$` outside a character class to `\z`, because .NET also matches `$` before a final line break.
    private static string AnchorAtEnd(string pattern)
    {
        StringBuilder anchored = new(pattern.Length + 2);
        bool isInClass = false;

        for (int i = 0; i < pattern.Length; i++)
        {
            char c = pattern[i];

            if (c == '\\' && i + 1 < pattern.Length)
            {
                _ = anchored.Append(c).Append(pattern[++i]);
                continue;
            }

            if (isInClass)
            {
                isInClass = c != ']';
            }
            else if (c == '[')
            {
                isInClass = true;
            }
            else if (c == '$')
            {
                _ = anchored.Append(@"\z");
                continue;
            }

            _ = anchored.Append(c);
        }

        return anchored.ToString();
    }

    private bool IsMatch(string text)
    {
        try
        {
            return _regex.IsMatch(text);
        }
        catch (RegexMatchTimeoutException)
        {
            return false;
        }
    }
}
