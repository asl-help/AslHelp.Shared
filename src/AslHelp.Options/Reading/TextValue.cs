using AslHelp.Options.Contracts;
using AslHelp.Options.Errors;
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

    // The JSON text of a pair is written into the root object, so it can nest one level less than a document.
    private const int JsonTextMaxDepth = OptionsReaderSettings.ReaderMaxDepth - 1;

    private static readonly JsonReaderOptions _readerOptions = new()
    {
        AllowTrailingCommas = true,
        CommentHandling = JsonCommentHandling.Skip,
        MaxDepth = JsonTextMaxDepth,
    };

    /// <summary>
    ///     Writes the document of the pairs, and returns the errors of texts that should be JSON and aren't.
    /// </summary>
    public static (byte[] Utf8, List<OptionsError> Errors) ToDocument(
        IReadOnlyList<KeyValuePair<string, string?>> pairs,
        TypeContract root)
    {
        Dictionary<string, List<string?>> byKey = [];
        List<string> keys = [];

        foreach (var (key, text) in pairs)
        {
            if (!byKey.TryGetValue(key, out var texts))
            {
                byKey.Add(key, texts = []);
                keys.Add(key);
            }

            texts.Add(text);
        }

        List<OptionsError> errors = [];
        using MemoryStream buffer = new();

        using (Utf8JsonWriter writer = new(buffer, new JsonWriterOptions { SkipValidation = true }))
        {
            writer.WriteStartObject();

            foreach (string key in keys)
            {
                var texts = byKey[key];
                var (target, path) = Resolve(root, key);

                // Half of a surrogate pair has no UTF-8 form, so the pair is an error, as the escape is in a document.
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
                    writer.WritePropertyName(key);
                    writer.WriteStartArray();

                    foreach (string? text in texts)
                    {
                        WriteScalar(writer, text, list.Item);
                    }

                    writer.WriteEndArray();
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

                // Any other member given twice keeps both, so the pass reports the key as set twice.
                foreach (string? text in texts)
                {
                    if (target is null || IsScalar(target) || text is null)
                    {
                        writer.WritePropertyName(key);
                        WriteScalar(writer, text, target);
                    }
                    else if (ReadJson(text, path!, errors) is { } utf8)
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

    // Returns the contract of the value a key reaches and the path of that value, or no contract for a key that
    // reaches no member, which the pass reports.
    private static (TypeContract? Target, OptionsPath? Path) Resolve(
        TypeContract root,
        string key)
    {
        if (root is not ObjectContract section)
        {
            return (null, null);
        }

        string[] names = key.Split(ColonSeparator);
        var path = OptionsPath.Document;

        for (int i = 0; i < names.Length; i++)
        {
            if (!section.TryGetMember(names[i], out var member))
            {
                return (null, null);
            }

            path = path.Append(member.Key);

            if (i == names.Length - 1)
            {
                return (member.Type, path);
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
                    return (dictionary.Value, path.Append(string.Join(":", names, i + 1, names.Length - i - 1)));
                }
                default:
                {
                    return (null, null);
                }
            }
        }

        return (null, null);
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
            case BoolContract when text is "true" or "false":
            {
                writer.WriteBooleanValue(text == "true");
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
        List<OptionsError> errors)
    {
        byte[] utf8 = Encoding.UTF8.GetBytes(text);

        try
        {
            Utf8JsonReader reader = new(utf8, _readerOptions);

            while (reader.Read())
            {
            }
        }
        catch (JsonException exception)
        {
            errors.Add(TextChecks.FindTooDeep(utf8, JsonTextMaxDepth) is var (_, inner)
                ? OptionsError.TooDeep(path.Append(inner).ToString(), OptionsReaderSettings.MaxDepth)
                : OptionsError.Syntax(path.ToString(), StjMessages.WithoutPosition(exception.Message)));

            return null;
        }

        if (TextChecks.FindUnpairedSurrogates(utf8) is [var (_, unpaired), ..])
        {
            errors.Add(OptionsError.Syntax(path.Append(unpaired).ToString(), SR.UnpairedSurrogate));
            return null;
        }

        return utf8;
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
