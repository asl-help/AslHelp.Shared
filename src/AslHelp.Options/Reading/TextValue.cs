using AslHelp.Options.Contracts;
using AslHelp.Options.Errors;
using AslHelp.Options.Json;
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.Json;

namespace AslHelp.Options.Reading;

/// <summary>
///     Converts the pairs of a text source into the JSON document they stand for, by the contract of each member.
/// </summary>
/// <remarks>
///     The keys stay as given, so the pass checks them like the keys of a document: colon keys, unknown keys and keys
///     set twice. A text becomes the JSON value its member reads, so its errors have the kinds and messages of a
///     document's.
/// </remarks>
internal static class TextValue
{
    private const char ColonSeparator = ':';

    /// <summary>
    ///     Writes the document of the pairs, and returns the errors of texts that should be JSON and aren't.
    /// </summary>
    /// <remarks>
    ///     The pairs whose keys reach the same member join 1 group, which is written with the key of its first pair. So
    ///     <c>--Size</c> and <c>--size</c> are 1 member when the settings match keys in any letter case.
    /// </remarks>
    public static (byte[] Utf8, List<OptionsError> Errors) ToDocument(
        IReadOnlyList<KeyValuePair<string, string?>> pairs,
        TypeContract root,
        OptionsReaderSettings settings)
    {
        Dictionary<string, PairGroup> groups = [with(StringComparer.Ordinal)];
        List<PairGroup> ordered = [];

        foreach (var (key, text) in pairs)
        {
            var (target, path, resolvedKey) = Resolve(root, key);

            if (!groups.TryGetValue(resolvedKey ?? key, out var group))
            {
                group = new(key, target, path, []);
                groups.Add(resolvedKey ?? key, group);
                ordered.Add(group);
            }

            group.Texts.Add(text);
        }

        List<OptionsError> errors = [];
        using MemoryStream buffer = new();

        using (Utf8JsonWriter writer = new(buffer, new JsonWriterOptions { SkipValidation = true }))
        {
            writer.WriteStartObject();

            foreach (var (key, target, path, texts) in ordered)
            {
                // Half of a surrogate pair doesn't have a UTF-8 form, so the pair is an error, as the escape is in a document.
                if (TextChecks.HasUnpairedSurrogate(key) || texts.Exists(static text => text is not null && TextChecks.HasUnpairedSurrogate(text)))
                {
                    errors.Add(OptionsError.Syntax(TextChecks.HasUnpairedSurrogate(key) ? "" : path?.ToString() ?? "", SR.UnpairedSurrogate));
                    continue;
                }

                // A null value in the pair is null for the member, also for a list or a flags enum.
                if (texts is [null] && target is ListContract or ChoiceContract { Names.IsFlags: true })
                {
                    writer.WritePropertyName(key);
                    writer.WriteNullValue();
                    continue;
                }

                if (target is ListContract list && IsScalar(list.Item))
                {
                    WriteList(writer, key, texts, list.Item, path!, settings, errors);
                    continue;
                }

                if (target is ChoiceContract { Names.IsFlags: true })
                {
                    writer.WritePropertyName(key);
                    writer.WriteStartArray();

                    foreach (string? text in texts)
                    {
                        WriteText(writer, text);
                    }

                    writer.WriteEndArray();
                    continue;
                }

                // Writes every text of any other member, so the pass treats a member given twice as a key that a document
                // sets twice.
                foreach (string? text in texts)
                {
                    if (target is null || IsScalar(target) || text is null)
                    {
                        writer.WritePropertyName(key);
                        WriteScalar(writer, text, target);
                    }
                    else if (ReadJson(text, path!, settings, errors) is { } utf8)
                    {
                        writer.WritePropertyName(key);
                        writer.WriteRawValue(utf8, skipInputValidation: true);
                    }
                }
            }

            writer.WriteEndObject();
        }

        return (buffer.ToArray(), errors);
    }

    // Returns the contract of the value a key reaches, the path of that value and the key spelled with the key of each
    // member. A key that doesn't reach a member doesn't get a contract and the pass reports it.
    private static (TypeContract? Target, OptionsPath? Path, string? ResolvedKey) Resolve(
        TypeContract root,
        string key)
    {
        if (root is not ObjectContract section)
        {
            return (null, null, null);
        }

        string[] names = key.Split(ColonSeparator);
        var path = OptionsPath.Document;
        string resolvedKey = "";

        for (int i = 0; i < names.Length; i++)
        {
            if (!section.TryGetMember(names[i], out var member))
            {
                return (null, null, null);
            }

            path = path.Append(member.Key);
            resolvedKey = i == 0 ? member.Key : resolvedKey + ColonSeparator + member.Key;

            if (i == names.Length - 1)
            {
                return (member.Type, path, resolvedKey);
            }

            switch (member.Type)
            {
                case ObjectContract next:
                {
                    section = next;
                    break;
                }
                case DictionaryContract dictionary:
                {
                    // Keeps the rest whole and in its letter case, because it's 1 key of the dictionary.
                    string rest = string.Join(":", names, i + 1, names.Length - i - 1);
                    return (dictionary.Value, path.Append(rest), resolvedKey + ColonSeparator + rest);
                }
                default:
                {
                    return (null, null, null);
                }
            }
        }

        return (null, null, null);
    }

    private static bool IsScalar(TypeContract type)
    {
        return type is IntegerContract or FloatContract or DecimalContract or BoolContract or StringContract
            or ChoiceContract { Names.IsFlags: false } or LeafContract { HasAuthorConverter: false };
    }

    // Writes a text as the JSON value its member reads: a number or a boolean as a literal when it's one, anything
    // else as a string, which the pass then checks like a string in a document.
    private static void WriteScalar(
        Utf8JsonWriter writer,
        string? text,
        TypeContract? type)
    {
        switch (type)
        {
            case IntegerContract or FloatContract or DecimalContract when text is not null && IsJsonNumber(text):
            {
                writer.WriteRawValue(text, skipInputValidation: true);
                break;
            }
            case BoolContract when AsciiCaseComparer.Instance.Equals(text, "true"):
            {
                writer.WriteBooleanValue(true);
                break;
            }
            case BoolContract when AsciiCaseComparer.Instance.Equals(text, "false"):
            {
                writer.WriteBooleanValue(false);
                break;
            }
            default:
            {
                WriteText(writer, text);
                break;
            }
        }
    }

    private static void WriteText(
        Utf8JsonWriter writer,
        string? text)
    {
        if (text is null)
        {
            writer.WriteNullValue();
        }
        else
        {
            writer.WriteStringValue(text);
        }
    }

    // Returns the UTF-8 of a text that is JSON, so it can be written as it is, or adds the error of the text, with the
    // same kind a document gets for it, and returns null.
    private static byte[]? ReadJson(
        string text,
        OptionsPath path,
        OptionsReaderSettings settings,
        List<OptionsError> errors)
    {
        byte[] utf8 = Encoding.UTF8.GetBytes(text);

        // The JSON text of a pair is written into the root object, so it can nest 1 level less than a document.
        int maxDepth = settings.ReaderMaxDepth - 1;

        try
        {
            Utf8JsonReader reader = new(utf8, settings.ReaderOptions with { MaxDepth = maxDepth });

            while (reader.Read())
            {
            }
        }
        catch (JsonException exception)
        {
            errors.Add(TextChecks.FindTooDeep(utf8, settings, maxDepth) is var (_, inner)
                ? OptionsError.TooDeep(path.Append(inner).ToString(), settings.MaxDepth)
                : OptionsError.Syntax(path.ToString(), StjErrors.WithoutPosition(exception.Message)));

            return null;
        }

        if (TextChecks.FindUnpairedSurrogates(utf8) is [var (_, unpaired), ..])
        {
            errors.Add(OptionsError.Syntax(path.Append(unpaired).ToString(), SR.UnpairedSurrogate));
            return null;
        }

        return utf8;
    }

    // Writes a list of single values with an item for each text, or with the items of a text that is a JSON array.
    // Drops the key at the first array text with an error, as the JSON text of any other member does, because the
    // items after it can't get their right indices then.
    private static void WriteList(
        Utf8JsonWriter writer,
        string key,
        List<string?> texts,
        TypeContract itemType,
        OptionsPath listPath,
        OptionsReaderSettings settings,
        List<OptionsError> errors)
    {
        int errorCount = errors.Count;
        var arrays = new List<ReadOnlyMemory<byte>>?[texts.Count];
        int count = 0;

        for (int i = 0; i < texts.Count; i++)
        {
            arrays[i] = texts[i] is { } text ? ReadArrayItems(text, listPath, count, settings, errors) : null;

            if (errors.Count > errorCount)
            {
                return;
            }

            count += arrays[i]?.Count ?? 1;
        }

        writer.WritePropertyName(key);
        writer.WriteStartArray();

        for (int i = 0; i < texts.Count; i++)
        {
            if (arrays[i] is not { } items)
            {
                WriteScalar(writer, texts[i], itemType);
                continue;
            }

            foreach (var item in items)
            {
                writer.WriteRawValue(item.Span, skipInputValidation: true);
            }
        }

        writer.WriteEndArray();
    }

    // Returns the items of a text that is a JSON array, with the comments and trailing commas the settings allow.
    // Returns null for any other text, because the caller reads that text as 1 item. Adds the error that a document
    // reports at the index of the item in the whole list and returns null when the array nests too deep or escapes half
    // a surrogate pair.
    private static List<ReadOnlyMemory<byte>>? ReadArrayItems(
        string text,
        OptionsPath listPath,
        int firstIndex,
        OptionsReaderSettings settings,
        List<OptionsError> errors)
    {
        // Returns early for a text that can't start an array, because a plain word would cost a failed parse. Only an
        // array or a comment can come after the white space of JSON.
        int first = 0;

        while (first < text.Length && text[first] is ' ' or '\t' or '\n' or '\r')
        {
            first++;
        }

        if (first == text.Length || text[first] is not ('[' or '/'))
        {
            return null;
        }

        byte[] utf8 = Encoding.UTF8.GetBytes(text);
        List<ReadOnlyMemory<byte>> items;

        // The array is written into the root object, so it can nest 1 level less than a document.
        int maxDepth = settings.ReaderMaxDepth - 1;

        try
        {
            Utf8JsonReader reader = new(utf8, settings.ReaderOptions with { MaxDepth = maxDepth });

            if (!reader.Read() || reader.TokenType != JsonTokenType.StartArray)
            {
                return null;
            }

            items = [];

            while (reader.Read() && reader.TokenType != JsonTokenType.EndArray)
            {
                int start = (int)reader.TokenStartIndex;
                reader.Skip();
                items.Add(utf8.AsMemory(start, (int)reader.BytesConsumed - start));
            }

            // Reads to the end, so a text with more after the array, such as a second array, is 1 item.
            while (reader.Read())
            {
            }
        }
        catch (JsonException)
        {
            if (TextChecks.FindTooDeep(utf8, settings, maxDepth) is var (_, inner))
            {
                errors.Add(OptionsError.TooDeep(listPath.Append(inner, firstIndex).ToString(), settings.MaxDepth));
            }

            return null;
        }

        if (TextChecks.FindUnpairedSurrogates(utf8) is [var (_, unpaired), ..])
        {
            errors.Add(OptionsError.Syntax(listPath.Append(unpaired, firstIndex).ToString(), SR.UnpairedSurrogate));
            return null;
        }

        return items;
    }

    // The number grammar of JSON: an optional minus, an integer part without a leading zero, then an optional
    // fraction and exponent.
    private static bool IsJsonNumber(string text)
    {
        int i = 0;

        if (i < text.Length && text[i] == '-')
        {
            i++;
        }

        if (i < text.Length && text[i] == '0')
        {
            i++;
        }
        else if (!SkipDigits(text, ref i))
        {
            return false;
        }

        if (i < text.Length && text[i] == '.')
        {
            i++;

            if (!SkipDigits(text, ref i))
            {
                return false;
            }
        }

        if (i < text.Length && text[i] is 'e' or 'E')
        {
            i++;

            if (i < text.Length && text[i] is '+' or '-')
            {
                i++;
            }

            if (!SkipDigits(text, ref i))
            {
                return false;
            }
        }

        return i == text.Length;
    }

    private static bool SkipDigits(
        string text,
        ref int i)
    {
        int start = i;

        while (i < text.Length && text[i] is >= '0' and <= '9')
        {
            i++;
        }

        return i > start;
    }
}

/// <summary>
///     The pairs whose keys reach the same member, with the key of the first pair, the contract and path of the member
///     and the text of each pair.
/// </summary>
file sealed record PairGroup(
    string Key,
    TypeContract? Target,
    OptionsPath? Path,
    List<string?> Texts);
