using AslHelp.Options.Contracts;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace AslHelp.Options.Tests;

// Splices the new keys into the text, so comments, repeated keys and the spelling of every other token stay.
internal static class CorpusKeys
{
    private static readonly JsonReaderOptions _readerOptions = new()
    {
        AllowTrailingCommas = true,
        CommentHandling = JsonCommentHandling.Allow,
        MaxDepth = 1000,
    };

    // Returns the text unchanged when it isn't JSON or the contract of the type can't be built.
    public static string Rename(
        string json,
        Type type,
        OptionsReaderSettings from,
        OptionsReaderSettings to)
    {
        (TypeContract? From, TypeContract? To) root;

        try
        {
            root = (RootContract.Get(type, from).Root, RootContract.Get(type, to).Root);
        }
        catch (InvalidOperationException)
        {
            return json;
        }

        byte[] utf8 = Encoding.UTF8.GetBytes(json);
        List<(int Start, int Length, string Key)> edits = [];
        Stack<(TypeContract? From, TypeContract? To)> containers = [];
        var next = root;

        try
        {
            Utf8JsonReader reader = new(utf8, _readerOptions);

            while (reader.Read())
            {
                switch (reader.TokenType)
                {
                    case JsonTokenType.PropertyName:
                    {
                        string key = reader.GetString()!;
                        (string renamed, next) = Map(containers.Peek(), key);

                        if (renamed != key)
                        {
                            edits.Add(((int)reader.TokenStartIndex, reader.ValueSpan.Length + 2, renamed));
                        }

                        break;
                    }
                    case JsonTokenType.StartObject or JsonTokenType.StartArray:
                    {
                        containers.Push(next);
                        next = reader.TokenType == JsonTokenType.StartArray ? ItemOf(next) : default;
                        break;
                    }
                    case JsonTokenType.EndObject or JsonTokenType.EndArray:
                    {
                        _ = containers.Pop();
                        next = containers.Count > 0 ? ItemOf(containers.Peek()) : default;
                        break;
                    }
                }
            }
        }
        catch (JsonException)
        {
            return json;
        }

        List<byte> renamedUtf8 = [.. utf8];

        foreach (var (start, length, key) in Enumerable.Reverse(edits))
        {
            renamedUtf8.RemoveRange(start, length);
            renamedUtf8.InsertRange(start, Quoted(key));
        }

        return Encoding.UTF8.GetString([.. renamedUtf8]);
    }

    private static (TypeContract? From, TypeContract? To) ItemOf((TypeContract? From, TypeContract? To) container)
    {
        return (container.From, container.To) is (ListContract from, ListContract to) ? (from.Item, to.Item) : default;
    }

    private static (string Key, (TypeContract? From, TypeContract? To) Value) Map(
        (TypeContract? From, TypeContract? To) container,
        string key)
    {
        if ((container.From, container.To) is (DictionaryContract fromDictionary, DictionaryContract toDictionary))
        {
            return (key, (fromDictionary.Value, toDictionary.Value));
        }

        if ((container.From, container.To) is not (ObjectContract fromSection, ObjectContract toSection))
        {
            return (key, default);
        }

        string[] names = key.Split(':');

        for (int i = 0; i < names.Length; i++)
        {
            if (!fromSection.TryGetMember(names[i], out var fromMember))
            {
                return (string.Join(":", names), default);
            }

            var toMember = toSection.Members.Single(member => member.MemberName == fromMember.MemberName);
            names[i] = toMember.Key;

            if (i == names.Length - 1)
            {
                return (string.Join(":", names), (fromMember.Type, toMember.Type));
            }

            if ((fromMember.Type, toMember.Type) is (ObjectContract fromNext, ObjectContract toNext))
            {
                (fromSection, toSection) = (fromNext, toNext);
                continue;
            }

            // Keeps the rest, because it's 1 key of the dictionary or doesn't reach a member.
            return (fromMember.Type, toMember.Type) is (DictionaryContract fromEntries, DictionaryContract toEntries)
                ? (string.Join(":", names), (fromEntries.Value, toEntries.Value))
                : (string.Join(":", names), default);
        }

        return (key, default);
    }

    private static byte[] Quoted(string key)
    {
        return Encoding.UTF8.GetBytes("\"" + JsonEncodedText.Encode(key, JavaScriptEncoder.UnsafeRelaxedJsonEscaping) + "\"");
    }
}
