using AslHelp.Options.Binding;
using System;
using System.Buffers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace AslHelp.Options;

/// <summary>
///     Provides a converter that binds a 32-bit integer written as a JSON number or as a <c>"0x"</c> hex string.
/// </summary>
/// <remarks>
///     The errors leave out the path of the value, because the converter doesn't get it. The binder checks every whole
///     number of a document with its path before the converter runs.
/// </remarks>
internal sealed class HexNumberConverter : JsonConverter<int>
{
    /// <inheritdoc/>
    public override int Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.Number)
        {
            if (reader.TryGetInt32(out int number))
            {
                return number;
            }

            string raw = GetRawText(ref reader);

            throw new JsonException(reader.TryGetDecimal(out decimal fraction) && HexNumber.IsFraction(fraction)
                ? SR.FormatWholeNumberInvalid(raw)
                : SR.FormatWholeNumberOutOfRange(raw));
        }

        if (reader.TokenType != JsonTokenType.String)
        {
            throw new JsonException(SR.WholeNumberNotANumberOrString);
        }

        string text = reader.GetString()!;

        if (HexNumber.TryParse(text, out int value, out bool isOutOfRange))
        {
            return value;
        }

        throw new JsonException(isOutOfRange ? SR.FormatWholeNumberOutOfRange(text) : SR.FormatWholeNumberInvalid(text));
    }

    /// <inheritdoc/>
    public override void Write(Utf8JsonWriter writer, int value, JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(writer);

        writer.WriteStringValue(value < 0 ? $"-0x{-(long)value:X}" : $"0x{value:X}");
    }

    // Checks whether the binder reads a value of `type` through this converter, which it does for every `int`, since
    // an `int` can't declare a converter of its own.
    internal static bool Binds(Type type)
    {
        return OptionsContract.GetUnderlyingType(type) == typeof(int);
    }

    private static string GetRawText(ref Utf8JsonReader reader)
    {
        return Encoding.UTF8.GetString(reader.HasValueSequence ? reader.ValueSequence.ToArray() : reader.ValueSpan.ToArray());
    }
}
