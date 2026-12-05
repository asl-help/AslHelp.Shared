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
/// <param name="context">The state of the check, which the checker shares with <paramref name="valueChecker"/>.</param>
/// <param name="valueChecker">The checker of the value of each entry.</param>
internal sealed class DictionaryChecker(
    CheckContext context,
    DocumentChecker valueChecker)
{
    /// <summary>
    ///     Merges the entries of every source by key, then checks and writes each of them.
    /// </summary>
    /// <param name="entries">The keys of every source, in source order.</param>
    /// <param name="dictionary">The contract of the dictionary.</param>
    /// <param name="rules">The rules of the member whose value is the dictionary.</param>
    /// <param name="path">The path of the dictionary.</param>
    /// <param name="anchor">The place an error about the whole dictionary points at.</param>
    /// <param name="depth">The depth of the entries.</param>
    /// <remarks>
    ///     An entry that a later source sets again replaces the earlier entry. A key that 1 source sets twice is a
    ///     duplicate when AllowDuplicateProperties is off. The keys compare after their conversion with Equals, as
    ///     System.Text.Json compares the keys it adds to a dictionary.
    /// </remarks>
    public void CheckDictionary(
        List<Entry> entries,
        DictionaryContract dictionary,
        ValueRules rules,
        OptionsPath path,
        Anchor anchor,
        int depth)
    {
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

            // The rest of a colon key is one dictionary key, so its value is the whole value of the entry.
            slot.Add(entry with { IsColon = false, ColonEntered = null });
        }

        context.Writer.WriteStartObject();

        foreach (object key in keys)
        {
            var slot = slots[key];

            // Writes a key of another type as the source spells it, because System.Text.Json reads that text back as
            // the same key.
            context.Writer.WritePropertyName(dictionary.Key is SerializerKeyContract ? slot[0].Key : (string)key);

            var entryPath = path.Append(slot[0].Key);
            valueChecker.CheckSlot(slot, dictionary.Value, dictionary.ValueIsNullable, rules.ForItems(), member: null, entryPath, depth);
        }

        context.Writer.WriteEndObject();

        context.Source = anchor.Source;
        ValueRuleChecker.CheckCounts(context, keys.Count, rules.Counts, SR.UnitEntry, SR.UnitEntries, path, anchor.Place, anchor.Token);
    }

    // Returns the key as the dictionary compares it: an integer as decimal text, an enum as the text of its underlying
    // number and a key of another type as the value System.Text.Json reads from it.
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
                    var error = OptionsError.OutOfRange(entryPath.ToString(), ScalarChecker.IntegerBounds(integer), entry.Key);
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

        string significant = digits.TrimStart('0') is { Length: > 0 } trimmed ? trimmed : "0";

        return WholeNumber.TryReadNumber((isNegative ? "-" + significant : significant).AsSpan(), out number);
    }
}
