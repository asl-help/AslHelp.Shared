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
///     Converts the pairs of a text source into a JSON document, by the contract of each member.
/// </summary>
internal static class TextValue
{
    private const char ColonSeparator = ':';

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

            // Groups by the resolved key, so `--Size` and `--size` are 1 member when the settings ignore letter case.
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

        using (Utf8JsonWriter writer = new(buffer, settings.WriterOptions))
        {
            writer.WriteStartObject();

            foreach (var (key, target, path, texts) in ordered)
            {
                // Reports an unpaired surrogate, because it doesn't have a UTF-8 form.
                if (TextChecks.HasUnpairedSurrogate(key) || texts.Exists(static text => text is not null && TextChecks.HasUnpairedSurrogate(text)))
                {
                    errors.Add(OptionsError.Syntax(TextChecks.HasUnpairedSurrogate(key) ? "" : path?.ToString() ?? "", SR.UnpairedSurrogate));
                    continue;
                }

                // Writes a single `null` for the member itself, not as an item of its list or flags.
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

                // Writes every text, so the check treats a member given twice like a repeated key of a document.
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

    // Returns `null` for every part when the key doesn't reach a member, which the check reports.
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
                    // Keeps the rest whole, because it's 1 key of the dictionary.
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

    // Writes a text that isn't a number or boolean literal as a string and leaves its errors to the check.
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

    // Returns the UTF-8 of a text that is valid JSON, or adds an error and returns `null`.
    private static byte[]? ReadJson(
        string text,
        OptionsPath path,
        OptionsReaderSettings settings,
        List<OptionsError> errors)
    {
        byte[] utf8 = Encoding.UTF8.GetBytes(text);

        // Allows 1 level less than a document, because the text is written into the root object.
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

            // Drops the whole key, because the items after the error can't get their right indices.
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

    // Returns `null` for a text that isn't a valid array, which the caller writes as 1 item unless there is an error.
    private static List<ReadOnlyMemory<byte>>? ReadArrayItems(
        string text,
        OptionsPath listPath,
        int firstIndex,
        OptionsReaderSettings settings,
        List<OptionsError> errors)
    {
        // Returns early when no array or comment can start here, because a plain word would cost a failed parse.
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

        // Allows 1 level less than a document, because the array is written into the root object.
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

    // Follows the number grammar of JSON in RFC 8259, section 6.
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
///     Represents the pairs whose keys reach the same member, with the key of the first pair.
/// </summary>
file sealed record PairGroup(
    string Key,
    TypeContract? Target,
    OptionsPath? Path,
    List<string?> Texts);
