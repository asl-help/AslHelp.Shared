using AslHelp.Options.Contracts;
using AslHelp.Options.Errors;
using AslHelp.Options.Reading.Numbers;
using System;
using System.Globalization;
using System.Linq;
using System.Text.Json;

namespace AslHelp.Options.Reading.Checks;

/// <summary>
///     Checks and writes numbers, booleans, strings, enum values and dictionary keys.
/// </summary>
internal static class ScalarChecker
{
    // The midpoint between float.MaxValue and 2^128, the least double that rounds to infinity as a float.
    private const double SingleLimit = 3.4028235677973366E+38;

    private static readonly ExactNumber.Parsed _decimalLimit = ExactNumber.Parsed.From("79228162514264337593543950335");

    // The exact value of double.MaxValue.
    private static readonly ExactNumber.Parsed _doubleLimit = ExactNumber.Parsed.From(
        "1797693134862315708145274237317043567980705675258449965989174768031572607800285387605895586327668781715"
        + "4045895351438246423432132688946418276846754670353751698604991057655128207624549009038932894407586850845"
        + "5133942304583236903222948165808559332123348274797826204144723168738177180919299881250404026184124858368");

    public static void CheckBoolean(
        CheckContext context,
        JsonElement value,
        OptionsPath path,
        SourcePlace place)
    {
        if (value.ValueKind is JsonValueKind.True or JsonValueKind.False)
        {
            context.Writer.WriteBooleanValue(value.ValueKind == JsonValueKind.True);
        }
        else
        {
            context.Report(OptionsError.TypeMismatch(path.ToString(), SR.ExpectBoolean, Actual(context, value)), place, PlaceToken.Value);
        }
    }

    public static void CheckChoice(
        CheckContext context,
        JsonElement value,
        ChoiceContract choice,
        OptionsPath path,
        SourcePlace place,
        int depth)
    {
        var names = choice.Names;

        if (!names.IsFlags || value.ValueKind != JsonValueKind.Array)
        {
            if (TryReadChoice(context, value, names, takesList: names.IsFlags, path, place, out ulong bits))
            {
                names.WriteNumber(context.Writer, bits);
            }

            return;
        }

        if (context.IsTooDeep(depth, path, place, PlaceToken.Value))
        {
            return;
        }

        ulong combined = 0;
        int index = 0;

        foreach (var item in value.EnumerateArray())
        {
            var itemPlace = place.Child(index);

            if (TryReadChoice(context, item, names, takesList: false, path.Append(index), itemPlace, out ulong bits))
            {
                combined |= bits;
            }

            index++;
        }

        names.WriteNumber(context.Writer, combined);
    }

    public static void CheckDecimal(
        CheckContext context,
        JsonElement value,
        ValueRules rules,
        OptionsPath path,
        SourcePlace place)
    {
        if (!ExpectNumber(context, value, path, place))
        {
            return;
        }

        string text = value.GetRawText();
        var parsed = ExactNumber.Parsed.From(text);

        if (!ExactNumber.ExponentFitsDecimal(parsed))
        {
            context.Report(OptionsError.ExponentOutOfRange(path.ToString(), text), place, PlaceToken.Value);
            return;
        }

        // Digits past the precision of decimal round, but a value past decimal.MaxValue doesn't fit, even when it
        // would round down to it.
        if (ExactNumber.CompareMagnitude(parsed, _decimalLimit) > 0
            || !decimal.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out _))
        {
            context.Report(OptionsError.OutOfRange(path.ToString(), SR.BoundsDecimal, text), place, PlaceToken.Value);
            return;
        }

        ValueRuleChecker.CheckRange(context, rules, text, text, path, place);
        context.Writer.WriteRawValue(text, skipInputValidation: true);
    }

    public static void CheckFloat(
        CheckContext context,
        JsonElement value,
        FloatContract number,
        ValueRules rules,
        OptionsPath path,
        SourcePlace place)
    {
        if (!ExpectNumber(context, value, path, place))
        {
            return;
        }

        string text = value.GetRawText();
        var parsed = ExactNumber.Parsed.From(text);

        if (!ExactNumber.ExponentFitsDouble(parsed))
        {
            context.Report(OptionsError.ExponentOutOfRange(path.ToString(), text), place, PlaceToken.Value);
            return;
        }

        // A double takes up to double.MaxValue exactly, so the schema can state the same limit. A float takes every
        // number that rounds to a finite float. System.Text.Json on .NET Framework reads a float as a double first,
        // and a double at the midpoint between float.MaxValue and 2^128 rounds to infinity, so the limit is that
        // double on every framework.
        bool fits = number.IsSingle
            ? double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double single) && Math.Abs(single) < SingleLimit
            : ExactNumber.CompareMagnitude(parsed, _doubleLimit) <= 0;

        if (!fits)
        {
            var error = OptionsError.OutOfRange(path.ToString(), number.IsSingle ? SR.BoundsSingle : SR.BoundsDouble, text);
            context.Report(error, place, PlaceToken.Value);
            return;
        }

        ValueRuleChecker.CheckRange(context, rules, text, text, path, place);
        context.Writer.WriteRawValue(text, skipInputValidation: true);
    }

    public static void CheckInteger(
        CheckContext context,
        JsonElement value,
        IntegerContract integer,
        ValueRules rules,
        OptionsPath path,
        SourcePlace place)
    {
        WholeNumber number;
        string text;

        switch (value.ValueKind)
        {
            case JsonValueKind.Number:
            {
                text = value.GetRawText();
                var status = WholeNumber.TryReadNumber(text.AsSpan(), out number);

                if (status == WholeNumberStatus.NotWhole)
                {
                    context.Report(OptionsError.NotWhole(path.ToString(), text), place, PlaceToken.Value);
                    return;
                }

                if (status == WholeNumberStatus.OutOfRange)
                {
                    context.Report(OptionsError.OutOfRange(path.ToString(), IntegerBounds(integer), text), place, PlaceToken.Value);
                    return;
                }

                break;
            }
            case JsonValueKind.String:
            {
                text = value.GetString()!;
                var status = WholeNumber.TryReadHex(text.AsSpan(), out number);

                if (status == WholeNumberStatus.Invalid || (number.IsNegative && !integer.IsSigned))
                {
                    // A text source writes every text that isn't a JSON number as a string, so it can be either form.
                    var error = context.IsTextSource
                        ? OptionsError.InvalidWholeText(path.ToString(), text)
                        : OptionsError.InvalidHex(path.ToString(), text);
                    context.Report(error, place, PlaceToken.Value);
                    return;
                }

                if (status == WholeNumberStatus.OutOfRange)
                {
                    context.Report(OptionsError.OutOfRange(path.ToString(), IntegerBounds(integer), text), place, PlaceToken.Value);
                    return;
                }

                break;
            }
            default:
            {
                var error = OptionsError.TypeMismatch(path.ToString(), SR.ExpectWholeNumber, JsonKinds.Name(value.ValueKind));
                context.Report(error, place, PlaceToken.Value);
                return;
            }
        }

        if (!number.IsBetween(integer.Minimum, integer.Maximum))
        {
            context.Report(OptionsError.OutOfRange(path.ToString(), IntegerBounds(integer), text), place, PlaceToken.Value);
            return;
        }

        ValueRuleChecker.CheckRange(context, rules, number.ToString(), text, path, place);

        if (integer.IsSigned)
        {
            context.Writer.WriteNumberValue(number.ToInt64());
        }
        else
        {
            context.Writer.WriteNumberValue(number.Magnitude);
        }
    }

    public static void CheckString(
        CheckContext context,
        JsonElement value,
        ValueRules rules,
        OptionsPath path,
        SourcePlace place)
    {
        if (context.ExpectKind(value, JsonValueKind.String, SR.KindString, path, place))
        {
            string text = value.GetString()!;
            ValueRuleChecker.CheckStringRules(context, text, rules, path, place);
            context.Writer.WriteStringValue(text);
        }
    }

    // Returns the key as the dictionary compares it: an integer as decimal text, an enum as the text of its underlying
    // number and a key of another type as the value System.Text.Json reads from it.
    public static object? NormalizeKey(
        CheckContext context,
        Entry entry,
        TypeContract keyType,
        OptionsPath dictionaryPath,
        OptionsPath entryPath)
    {
        switch (keyType)
        {
            case IntegerContract integer:
            {
                bool isHex = entry.Key.StartsWith("0x", StringComparison.OrdinalIgnoreCase)
                    || entry.Key.StartsWith("-0x", StringComparison.OrdinalIgnoreCase);
                var status = isHex
                    ? WholeNumber.TryReadHex(entry.Key.AsSpan(), out var number)
                    : ReadDecimalKey(entry.Key, integer.IsSigned, out number);

                if (status is WholeNumberStatus.Invalid or WholeNumberStatus.NotWhole || (number.IsNegative && !integer.IsSigned && isHex))
                {
                    context.Report(OptionsError.InvalidKey(entryPath.ToString(), dictionaryPath.ToString(), entry.Key), entry.Place, PlaceToken.Key);
                    return null;
                }

                if (status == WholeNumberStatus.OutOfRange || !number.IsBetween(integer.Minimum, integer.Maximum))
                {
                    context.Report(OptionsError.OutOfRange(entryPath.ToString(), IntegerBounds(integer), entry.Key), entry.Place, PlaceToken.Key);
                    return null;
                }

                return number.ToString();
            }
            case ChoiceContract choice:
            {
                if (choice.Names.TryParse(entry.Key, out ulong bits))
                {
                    return choice.Names.IsSigned
                        ? unchecked((long)bits).ToString(CultureInfo.InvariantCulture)
                        : bits.ToString(CultureInfo.InvariantCulture);
                }

                context.Report(OptionsError.UnknownChoice(entryPath.ToString(), choice.Names.DisplayList, entry.Key), entry.Place, PlaceToken.Key);
                return null;
            }
            case SerializerKeyContract serializerKey:
            {
                if (serializerKey.Read(entry.Key) is { } key)
                {
                    return key;
                }

                string keyTypeName = TypeNames.Display(serializerKey.Type);
                var error = OptionsError.InvalidKeyOfType(entryPath.ToString(), dictionaryPath.ToString(), entry.Key, keyTypeName);
                context.Report(error, entry.Place, PlaceToken.Key);
                return null;
            }
            default:
            {
                return entry.Key;
            }
        }
    }

    // Names the kind of a value that has the wrong kind, or the text itself for a text source.
    private static string Actual(
        CheckContext context,
        JsonElement value)
    {
        return value.ValueKind == JsonValueKind.String && context.IsTextSource
            ? $"\"{OptionsError.Printable(value.GetString()!)}\""
            : JsonKinds.Name(value.ValueKind);
    }

    private static string ChoiceBounds(ChoiceNames names)
    {
        return SR.FormatBoundsBetween(names.Minimum.ToString(CultureInfo.InvariantCulture), names.Maximum.ToString(CultureInfo.InvariantCulture));
    }

    // A number of a text source that isn't a JSON number arrives as a string, and its error is about the text.
    private static bool ExpectNumber(
        CheckContext context,
        JsonElement value,
        OptionsPath path,
        SourcePlace place)
    {
        if (value.ValueKind == JsonValueKind.String && context.IsTextSource)
        {
            context.Report(OptionsError.InvalidNumber(path.ToString(), value.GetString()!), place, PlaceToken.Value);
            return false;
        }

        return context.ExpectKind(value, JsonValueKind.Number, SR.KindNumber, path, place);
    }

    private static string IntegerBounds(IntegerContract integer)
    {
        return SR.FormatBoundsBetween(integer.Minimum.ToString(CultureInfo.InvariantCulture), integer.Maximum.ToString(CultureInfo.InvariantCulture));
    }

    // A decimal key is digits, also with leading zeros, as System.Text.Json reads an integer key. A key of a signed type
    // can start with a plus or a minus, which System.Text.Json refuses for an unsigned type. The digits go to
    // TryReadNumber without the zeros, because a JSON number can't start with them.
    private static WholeNumberStatus ReadDecimalKey(
        string key,
        bool isSigned,
        out WholeNumber number)
    {
        number = default;
        bool isNegative = isSigned && key.StartsWith('-', StringComparison.Ordinal);
        var digits = isNegative || (isSigned && key.StartsWith('+', StringComparison.Ordinal)) ? key[1..] : key;

        if (digits.Length == 0 || !digits.All(static c => c is >= '0' and <= '9'))
        {
            return WholeNumberStatus.Invalid;
        }

        string significant = digits.TrimStart('0') is { Length: > 0 } trimmed ? trimmed : "0";

        return WholeNumber.TryReadNumber((isNegative ? "-" + significant : significant).AsSpan(), out number);
    }

    // Reads 1 string or number of an enum, or reports why it doesn't read. The message for a value of another kind also
    // offers a list when takesList is on, because a flags value can be a list.
    private static bool TryReadChoice(
        CheckContext context,
        JsonElement value,
        ChoiceNames names,
        bool takesList,
        OptionsPath path,
        SourcePlace place,
        out ulong bits)
    {
        if (names.TryRead(value, out bits))
        {
            return true;
        }

        string text = value.ValueKind == JsonValueKind.String ? value.GetString()! : value.GetRawText();
        var error = value.ValueKind switch
        {
            JsonValueKind.String => OptionsError.UnknownChoice(path.ToString(), names.DisplayList, text),
            JsonValueKind.Number when names.AllowsNumbers && WholeNumber.TryReadNumber(text.AsSpan(), out _) == WholeNumberStatus.NotWhole
                => OptionsError.NotWhole(path.ToString(), text),
            JsonValueKind.Number when names.AllowsNumbers => OptionsError.OutOfRange(path.ToString(), ChoiceBounds(names), text),
            _ => OptionsError.TypeMismatch(
                path.ToString(),
                takesList ? SR.ExpectFlags : SR.FormatExpectChoice(names.DisplayList),
                JsonKinds.Name(value.ValueKind)),
        };

        context.Report(error, place, PlaceToken.Value);
        return false;
    }
}
