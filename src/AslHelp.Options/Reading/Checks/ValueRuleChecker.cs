using AslHelp.Options.Contracts;
using AslHelp.Options.Errors;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace AslHelp.Options.Reading.Checks;

/// <summary>
///     Checks a value against the rules of its validation attributes: <c>[Range]</c>, the lengths, the counts, the
///     patterns and <c>[Required]</c>.
/// </summary>
internal static class ValueRuleChecker
{
    public static void CheckCounts(
        CheckContext context,
        int count,
        IReadOnlyList<CountRule> rules,
        string unit,
        string units,
        OptionsPath path,
        SourcePlace place,
        PlaceToken token)
    {
        foreach (var rule in rules)
        {
            if (count < rule.Minimum || count > rule.Maximum)
            {
                context.Report(rule.HasAuthorMessage
                    ? AuthorError(OptionsErrorKind.InvalidLength, path.ToString(), rule)
                    : OptionsError.InvalidLength(path.ToString(), CountText(rule.Minimum, rule.Maximum, unit, units), count), place, token);
            }
        }
    }

    // Compares the number against each [Range], exactly, as a JSON Schema validator compares it against the schema's
    // bounds. The number is decimal text, and the message shows the text the source has, such as a hex string.
    public static void CheckRange(
        CheckContext context,
        ValueRules rules,
        string number,
        string text,
        OptionsPath path,
        SourcePlace place)
    {
        for (int i = 0; i < rules.Items.Count; i++)
        {
            if (rules.Items[i] is not RangeRule rule || rule.Admits(number))
            {
                continue;
            }

            var error = rule.HasAuthorMessage
                ? AuthorError(OptionsErrorKind.OutOfRange, path.ToString(), rule)
                : OptionsError.OutOfRange(path.ToString(), RangeBounds(rule), text);

            context.Report(error, place, PlaceToken.Value);
        }
    }

    public static void CheckStringRules(
        CheckContext context,
        string text,
        ValueRules rules,
        OptionsPath path,
        SourcePlace place)
    {
        if (rules.Required is { AllowEmptyStrings: false } required && IsBlank(text))
        {
            context.Report(required.HasAuthorMessage
                ? AuthorError(OptionsErrorKind.MissingRequired, path.ToString(), required)
                : OptionsError.Empty(path.ToString()), place, PlaceToken.Value);
        }

        foreach (var rule in rules.Items)
        {
            if (rule is LengthRule length && CountCodePoints(text) is var count && (count < length.Minimum || count > length.Maximum))
            {
                var error = length.HasAuthorMessage
                    ? AuthorError(OptionsErrorKind.InvalidLength, path.ToString(), length)
                    : OptionsError.InvalidLength(
                        path.ToString(),
                        CountText(length.Minimum, length.Maximum, SR.UnitCharacter, SR.UnitCharacters),
                        count);

                context.Report(error, place, PlaceToken.Value);
            }
            else if (rule is PatternRule pattern)
            {
                CheckPattern(context, text, pattern, path, place);
            }
        }

        CheckCounts(context, CountCodePoints(text), rules.Counts, SR.UnitCharacter, SR.UnitCharacters, path, place, PlaceToken.Value);
    }

    // [Required] with a message of the author's uses it for a missing or null value too, as for an empty string.
    public static OptionsError MissingRequired(
        MemberContract member,
        OptionsPath path)
    {
        return member.Required is { HasAuthorMessage: true } required
            ? AuthorError(OptionsErrorKind.MissingRequired, path.ToString(), required)
            : OptionsError.MissingRequired(path.ToString());
    }

    // Creates the error of a rule whose attribute has a message of the author's, formatted with the quoted path.
    private static OptionsError AuthorError(
        OptionsErrorKind kind,
        string path,
        ValueRule rule)
    {
        return OptionsError.FromAuthor(kind, path, rule.FormatAuthorMessage(OptionsError.Subject(path)));
    }

    private static void CheckPattern(
        CheckContext context,
        string text,
        PatternRule pattern,
        OptionsPath path,
        SourcePlace place)
    {
        try
        {
            if (pattern.Regex.IsMatch(text))
            {
                return;
            }

            context.Report(pattern.HasAuthorMessage
                ? AuthorError(OptionsErrorKind.PatternMismatch, path.ToString(), pattern)
                : OptionsError.PatternMismatch(path.ToString(), pattern.Pattern), place, PlaceToken.Value);
        }
        catch (RegexMatchTimeoutException)
        {
            context.Report(OptionsError.PatternTimeout(path.ToString(), pattern.Pattern), place, PlaceToken.Value);
        }
    }

    // Counts Unicode code points, as JSON Schema counts the length of a string.
    private static int CountCodePoints(string text)
    {
        int count = text.Length;

        for (int i = 0; i + 1 < text.Length; i++)
        {
            if (char.IsSurrogatePair(text[i], text[i + 1]))
            {
                count--;
                i++;
            }
        }

        return count;
    }

    private static string CountText(
        int minimum,
        int maximum,
        string unit,
        string units)
    {
        string unitFor(int count)
        {
            return count == 1 ? unit : units;
        }

        return (minimum, maximum) switch
        {
            (0, _) => SR.FormatCountAtMost(maximum, unitFor(maximum)),
            (_, int.MaxValue) => SR.FormatCountAtLeast(minimum, unitFor(minimum)),
            _ => SR.FormatCountBetween(minimum, maximum, units),
        };
    }

    // White space for [Required] is U+0020 and U+0009 to U+000D, as the schema pattern states it.
    private static bool IsBlank(string text)
    {
        foreach (char c in text)
        {
            if (c is not (' ' or (>= '\t' and <= '\r')))
            {
                return false;
            }
        }

        return true;
    }

    // An infinite bound leaves its side open, so the text names only the other side.
    private static string RangeBounds(RangeRule rule)
    {
        if (!rule.MinimumIsExclusive && !rule.MaximumIsExclusive && !rule.Minimum.IsInfinite && !rule.Maximum.IsInfinite)
        {
            return SR.FormatBoundsBetween(rule.Minimum.Text, rule.Maximum.Text);
        }

        string? lower = rule.Minimum.IsInfinite ? null
            : rule.MinimumIsExclusive ? SR.FormatBoundAbove(rule.Minimum.Text)
            : SR.FormatBoundAtLeast(rule.Minimum.Text);
        string? upper = rule.Maximum.IsInfinite ? null
            : rule.MaximumIsExclusive ? SR.FormatBoundBelow(rule.Maximum.Text)
            : SR.FormatBoundAtMost(rule.Maximum.Text);

        return lower is not null && upper is not null ? SR.FormatBoundsBoth(lower, upper) : lower ?? upper!;
    }
}
