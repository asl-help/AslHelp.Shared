using AslHelp.Options.Contracts;
using AslHelp.Options.Errors;
using AslHelp.Options.Numbers;
using System;
using System.Collections.Generic;
using System.Globalization;

namespace AslHelp.Options.Reading.Checks;

/// <summary>
///     Checks and writes the merged entries of a dictionary, with each key in the form the dictionary compares.
/// </summary>
internal sealed class DictionaryChecker(
    CheckContext context,
    DocumentChecker valueChecker)
{
    public void CheckDictionary(
        List<Entry> entries,
        DictionaryContract dictionary,
        ValueRules rules,
        OptionsPath path,
        Anchor anchor,
        int depth)
    {
        // Compares the keys after their conversion, because System.Text.Json does too.
        Dictionary<object, List<Entry>> slots = [];
        List<object> keys = [];

        foreach (var entry in entries)
        {
            context.Source = entry.Source;
            var entryPath = path.Append(entry.Key);

            if (NormalizeKey(entry, dictionary.Key, path, entryPath) is not { } key)
            {
                continue;
            }

            if (!slots.TryGetValue(key, out var slot))
            {
                slots.Add(key, slot = []);
                keys.Add(key);
            }
            else if (!context.AllowsDuplicateKeys && slot[^1].Source == entry.Source)
            {
                context.Report(OptionsError.DuplicateKey(entryPath.ToString()), entry.Place, PlaceToken.Key);
                continue;
            }

            // Clears the colon state, because the rest of a colon key is 1 key of the dictionary.
            slot.Add(entry with { IsColon = false, ColonEntered = null });
        }

        context.Writer.WriteStartObject();

        foreach (object key in keys)
        {
            var slot = slots[key];

            // Writes a key of another type as the source spells it, because System.Text.Json reads that text as the same key.
            context.Writer.WritePropertyName(dictionary.Key is SerializerKeyContract ? slot[0].Key : (string)key);

            var entryPath = path.Append(slot[0].Key);
            valueChecker.CheckSlot(slot, dictionary.Value, dictionary.ValueIsNullable, rules.ForItems(), member: null, entryPath, depth);
        }

        context.Writer.WriteEndObject();

        context.Source = anchor.Source;
        ValueRuleChecker.CheckCounts(context, keys.Count, rules.Counts, SR.UnitEntry, SR.UnitEntries, path, anchor.Place, anchor.Token);
    }

    // Returns the key in the form the dictionary compares, or `null` for an invalid key, which it reports.
    private object? NormalizeKey(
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
                    var error = OptionsError.OutOfRange(entryPath.ToString(), integer.FormatBounds(), entry.Key);
                    context.Report(error, entry.Place, PlaceToken.Key);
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

    // Takes leading zeros, and a sign for a signed type, because System.Text.Json does too.
    private static WholeNumberStatus ReadDecimalKey(
        string key,
        bool isSigned,
        out WholeNumber number)
    {
        number = default;
        bool isNegative = isSigned && key.StartsWith('-', StringComparison.Ordinal);
        var digits = isNegative || (isSigned && key.StartsWith('+', StringComparison.Ordinal)) ? key[1..] : key;

        if (digits.Length == 0)
        {
            return WholeNumberStatus.Invalid;
        }

        foreach (char c in digits)
        {
            if (c is not (>= '0' and <= '9'))
            {
                return WholeNumberStatus.Invalid;
            }
        }

        // Drops the leading zeros, because `TryReadNumber` reads a JSON number, which can't start with them.
        string significant = digits.TrimStart('0') is { Length: > 0 } trimmed ? trimmed : "0";

        return WholeNumber.TryReadNumber((isNegative ? "-" + significant : significant).AsSpan(), out number);
    }
}
