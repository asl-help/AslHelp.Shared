using AslHelp.Options.Contracts;
using AslHelp.Options.Errors;
using AslHelp.Options.Numbers;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace AslHelp.Options.Reading;

/// <summary>
///     Writes a .NET value as the JSON a document would write for it, following the contract of its type.
/// </summary>
internal static class ContractWriter
{
    /// <summary>
    ///     Writes a bool, number, string or plain enum value, or returns <see langword="null"/> for another contract or
    ///     a value without a JSON form.
    /// </summary>
    public static JsonNode? WriteScalar(
        object value,
        TypeContract type)
    {
        return type switch
        {
            IntegerContract when value is nint native => native,
            IntegerContract when value is nuint native => native,
            IntegerContract { IsSigned: true } => Convert.ToInt64(value, null),
            IntegerContract => Convert.ToUInt64(value, null),
            FloatContract when value is float single
                => float.IsNaN(single) || float.IsInfinity(single) ? null : JsonNode.Parse(ExactNumber.Text(single)),
            FloatContract when value is double real
                => double.IsNaN(real) || double.IsInfinity(real) ? null : JsonNode.Parse(ExactNumber.Text(real)),
            DecimalContract => (decimal)value,
            BoolContract => (bool)value,
            StringContract => TextChecks.HasUnpairedSurrogate((string)value) ? null : (string)value,
            ChoiceContract { Names.IsFlags: false } choice => choice.Names.FindName(choice.Names.ToBits(value)),
            _ => null,
        };
    }

    /// <summary>
    ///     Writes the set members of an instance as a document, or adds an error and returns <see langword="null"/> for
    ///     a value without a JSON form.
    /// </summary>
    public static byte[]? WriteSetMembers(
        object instance,
        ObjectContract section,
        OptionsReaderSettings settings,
        List<OptionsError> errors)
    {
        using MemoryStream buffer = new();
        int errorCount = errors.Count;

        using (Utf8JsonWriter writer = new(buffer, settings.WriterOptions))
        {
            WriteObject(writer, instance, section, OptionsPath.Document, depth: 1, settings, errors);
        }

        return errors.Count == errorCount ? buffer.ToArray() : null;
    }

    private static void WriteObject(
        Utf8JsonWriter writer,
        object instance,
        ObjectContract section,
        OptionsPath path,
        int depth,
        OptionsReaderSettings settings,
        List<OptionsError> errors)
    {
        writer.WriteStartObject();

        foreach (var member in section.Members)
        {
            var type = member.Property.PropertyType;

            // Throws for a member that can't be `null`, because its default can't be told apart from a set value.
            if (type.IsValueType && Nullable.GetUnderlyingType(type) is null)
            {
                throw new InvalidOperationException(SR.FormatContractObjectSourceValueMember(member.Label));
            }

            // Throws, because the read would add the items that a new instance starts with a second time.
            if (member.IsPopulated && member.Type is CollectionContract && member.StartsWithItems)
            {
                throw new InvalidOperationException(SR.FormatContractObjectSourcePopulatedMember(member.Label));
            }

            object? value = member.Property.Get?.Invoke(instance);

            if (value is null || (member.Type is CollectionContract && IsDefaultStruct(value)))
            {
                continue;
            }

            writer.WritePropertyName(member.Key);
            WriteValue(writer, value, member.Type, path.Append(member.Key), depth, settings, errors);
        }

        writer.WriteEndObject();
    }

    // Finds a default struct collection, such as an `ImmutableArray<T>`, because it doesn't have items to enumerate.
    private static bool IsDefaultStruct(object collection)
    {
        var type = collection.GetType();

        return type.IsValueType && collection.Equals(Activator.CreateInstance(type));
    }

    private static void WriteValue(
        Utf8JsonWriter writer,
        object? value,
        TypeContract type,
        OptionsPath path,
        int depth,
        OptionsReaderSettings settings,
        List<OptionsError> errors)
    {
        if (value is null)
        {
            writer.WriteNullValue();
            return;
        }

        // Also stops a collection that contains itself, because it reaches the depth limit or the end of the stack.
        if (type is ObjectContract or CollectionContract && (depth >= settings.MaxDepth || !ExecutionStack.IsSufficient()))
        {
            if (!errors.Exists(static error => error.Kind == OptionsErrorKind.TooDeep))
            {
                errors.Add(OptionsError.TooDeep(path.ToString(), Math.Min(depth, settings.MaxDepth)));
            }

            return;
        }

        switch (type)
        {
            case ObjectContract section:
            {
                WriteObject(writer, value, section, path, depth + 1, settings, errors);
                break;
            }
            case ListContract list:
            {
                writer.WriteStartArray();
                int index = 0;

                foreach (object? item in (IEnumerable)value)
                {
                    WriteValue(writer, item, list.Item, path.Append(index++), depth + 1, settings, errors);
                }

                writer.WriteEndArray();
                break;
            }
            case DictionaryContract dictionary:
            {
                writer.WriteStartObject();

                foreach (DictionaryEntry entry in (IDictionary)value)
                {
                    // Reports a key that System.Text.Json can't write, such as an infinite double.
                    if (KeyText(entry.Key, dictionary.Key) is not { } key)
                    {
                        errors.Add(OptionsError.InvalidValue(path.ToString(), message: null));
                        continue;
                    }

                    if (TextChecks.HasUnpairedSurrogate(key))
                    {
                        errors.Add(OptionsError.Syntax(path.ToString(), SR.UnpairedSurrogate));
                        continue;
                    }

                    writer.WritePropertyName(key);
                    WriteValue(writer, entry.Value, dictionary.Value, path.Append(key), depth + 1, settings, errors);
                }

                writer.WriteEndObject();
                break;
            }
            case ChoiceContract { Names.IsFlags: true } choice:
            {
                WriteFlags(writer, choice.Names, choice.Names.ToBits(value));
                break;
            }
            case FloatContract number when Convert.ToDouble(value, null) is var real && (double.IsNaN(real) || double.IsInfinity(real)):
            {
                string text = double.IsNaN(real) ? "NaN" : real > 0 ? "Infinity" : "-Infinity";
                errors.Add(OptionsError.OutOfRange(path.ToString(), number.IsSingle ? SR.BoundsSingle : SR.BoundsDouble, text));
                break;
            }
            case StringContract when TextChecks.HasUnpairedSurrogate((string)value):
            {
                errors.Add(OptionsError.Syntax(path.ToString(), SR.UnpairedSurrogate));
                break;
            }
            case ChoiceContract choice:
            {
                ulong bits = choice.Names.ToBits(value);

                if (choice.Names.FindName(bits) is { } name)
                {
                    writer.WriteStringValue(name);
                }
                else
                {
                    // Writes a value without a name as its number, which the check reads or reports depending on the settings.
                    choice.Names.WriteNumber(writer, bits);
                }

                break;
            }
            case AnyContract or LeafContract:
            {
                WriteSerialized(writer, value, type, path, settings, errors);
                break;
            }
            default:
            {
                WriteScalar(value, type)!.WriteTo(writer);
                break;
            }
        }
    }

    private static void WriteSerialized(
        Utf8JsonWriter writer,
        object value,
        TypeContract type,
        OptionsPath path,
        OptionsReaderSettings settings,
        List<OptionsError> errors)
    {
        // Looks for an unpaired surrogate first, because System.Text.Json writes it as U+FFFD without an error.
        if (HasUnpairedSurrogate(value, depth: 0, settings))
        {
            errors.Add(OptionsError.Syntax(path.ToString(), SR.UnpairedSurrogate));
            return;
        }

        byte[] utf8;

        try
        {
            utf8 = type is LeafContract leaf
                ? JsonSerializer.SerializeToUtf8Bytes(value, leaf.ValueTypeInfo)
                : JsonSerializer.SerializeToUtf8Bytes(value, value.GetType(), settings.BindOptions);
        }
        catch (JsonException)
        {
            errors.Add(OptionsError.TooDeep(path.ToString(), settings.MaxDepth));
            return;
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException or InvalidOperationException)
        {
            errors.Add(OptionsError.InvalidValue(path.ToString(), message: null));
            return;
        }

        writer.WriteRawValue(utf8, skipInputValidation: true);
    }

    private static bool HasUnpairedSurrogate(
        object? value,
        int depth,
        OptionsReaderSettings settings)
    {
        // Checks the stack too, because a `MaxDepth` up to `int.MaxValue` doesn't bound the recursion.
        if (depth > settings.MaxDepth || !ExecutionStack.IsSufficient())
        {
            return false;
        }

        switch (value)
        {
            case string text:
            {
                return TextChecks.HasUnpairedSurrogate(text);
            }
            case char character:
            {
                return char.IsSurrogate(character);
            }
            case JsonElement element:
            {
                return element.ValueKind != JsonValueKind.Undefined
                    && TextChecks.FindUnpairedSurrogates(JsonMarshal.GetRawUtf8Value(element)) is not null;
            }
            case JsonValue node:
            {
                return node.TryGetValue(out JsonElement element) ? HasUnpairedSurrogate(element, depth, settings)
                    : node.TryGetValue(out string? text) ? HasUnpairedSurrogate(text, depth, settings)
                    : node.TryGetValue(out char character) && char.IsSurrogate(character);
            }
            case JsonObject node:
            {
                return node.Any(property =>
                    TextChecks.HasUnpairedSurrogate(property.Key) || HasUnpairedSurrogate(property.Value, depth + 1, settings));
            }
            case IDictionary dictionary:
            {
                foreach (DictionaryEntry entry in dictionary)
                {
                    if (HasUnpairedSurrogate(entry.Key, depth + 1, settings) || HasUnpairedSurrogate(entry.Value, depth + 1, settings))
                    {
                        return true;
                    }
                }

                return false;
            }
            case IEnumerable items:
            {
                foreach (object? item in items)
                {
                    if (HasUnpairedSurrogate(item, depth + 1, settings))
                    {
                        return true;
                    }
                }

                return false;
            }
            default:
            {
                return false;
            }
        }
    }

    private static void WriteFlags(
        Utf8JsonWriter writer,
        ChoiceNames names,
        ulong bits)
    {
        writer.WriteStartArray();

        if (names.FindName(bits) is { } whole)
        {
            writer.WriteStringValue(whole);
        }
        else
        {
            ulong named = 0;

            foreach (var entry in SetFlags(names, bits))
            {
                writer.WriteStringValue(entry.Name);
                named |= entry.Bits;
            }

            // Writes the bits without a name as a number, which the check reads or reports depending on the settings.
            if ((bits & ~named) != 0)
            {
                names.WriteNumber(writer, bits & ~named);
            }
        }

        writer.WriteEndArray();
    }

    // Returns the members with exactly 1 flag that are set in the bits.
    private static IEnumerable<ChoiceName> SetFlags(
        ChoiceNames names,
        ulong bits)
    {
        return names.Entries.Where(entry =>
            !entry.IsAlias && entry.Bits != 0 && (entry.Bits & (entry.Bits - 1)) == 0 && (bits & entry.Bits) == entry.Bits);
    }

    // Returns a number for a bit without a member, because System.Text.Json can't read names and a number in 1 key.
    private static string ChoiceKeyText(
        ChoiceNames names,
        ulong bits)
    {
        if (names.FindName(bits) is { } name)
        {
            return name;
        }

        var flags = names.IsFlags ? SetFlags(names, bits).ToList() : [];

        return flags.Count > 0 && flags.Aggregate(0UL, static (named, entry) => named | entry.Bits) == bits
            ? string.Join(", ", flags.Select(static entry => entry.Name))
            : names.IsSigned ? unchecked((long)bits).ToString(CultureInfo.InvariantCulture) : bits.ToString(CultureInfo.InvariantCulture);
    }

    private static string? KeyText(
        object key,
        TypeContract keyType)
    {
        return keyType switch
        {
            ChoiceContract choice => ChoiceKeyText(choice.Names, choice.Names.ToBits(key)),
            IntegerContract => Convert.ToString(key, CultureInfo.InvariantCulture)!,
            SerializerKeyContract serializerKey => serializerKey.Write(key),
            _ => (string)key,
        };
    }
}
