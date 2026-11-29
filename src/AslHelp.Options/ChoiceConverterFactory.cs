using AslHelp.Options.Binding;
using System;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace AslHelp.Options;

/// <summary>
///     Provides the converters that bind an enum option from the spellings <see cref="Choice"/> reads.
/// </summary>
/// <remarks>
///     An enum marked with a <see cref="JsonConverterAttribute"/> binds through that converter instead, because a
///     converter in the options would otherwise take precedence over the one the enum declares.
/// </remarks>
internal sealed class ChoiceConverterFactory : JsonConverterFactory
{
    /// <inheritdoc/>
    public override bool CanConvert(Type typeToConvert)
    {
        ArgumentNullException.ThrowIfNull(typeToConvert);

        return IsChoice(typeToConvert);
    }

    /// <inheritdoc/>
    public override JsonConverter CreateConverter(Type typeToConvert, JsonSerializerOptions options)
    {
        return (JsonConverter)Activator.CreateInstance(typeof(ChoiceConverter<>).MakeGenericType(typeToConvert))!;
    }

    // Checks whether the binder reads a value of `type`, or of the enum a nullable `type` wraps, through a converter
    // this factory creates.
    internal static bool Binds(Type type)
    {
        return IsChoice(OptionsContract.GetUnderlyingType(type));
    }

    private static bool IsChoice(Type type)
    {
        return type.IsEnum && !type.IsDefined(typeof(JsonConverterAttribute), inherit: false);
    }
}

/// <summary>
///     Provides a converter that binds an enum option from the spellings <see cref="Choice"/> reads.
/// </summary>
/// <typeparam name="TEnum">The enum whose members are the choices.</typeparam>
internal sealed class ChoiceConverter<TEnum> : JsonConverter<TEnum>
    where TEnum : struct, Enum
{
    /// <inheritdoc/>
    /// <remarks>
    ///     The error leaves out the path of the value, because the converter doesn't get it. The binder checks every
    ///     choice of a document with its path before the converter runs.
    /// </remarks>
    public override TEnum Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType != JsonTokenType.String)
        {
            throw new JsonException(SR.FormatChoiceNotAString(Choice.GetDisplayList(typeof(TEnum))));
        }

        string text = reader.GetString()!;

        return Choice.TryParse(text, out TEnum value)
            ? value
            : throw new JsonException(SR.FormatUnknownChoice(text, Choice.GetDisplayList(typeof(TEnum))));
    }

    /// <inheritdoc/>
    /// <remarks>
    ///     A value no member of the enum has fails, because no spelling would read it back.
    /// </remarks>
    public override void Write(Utf8JsonWriter writer, TEnum value, JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(writer);

        string name = Choice.GetName(typeof(TEnum), value)
            ?? throw new JsonException(SR.FormatUnknownChoice(value.ToString(), Choice.GetDisplayList(typeof(TEnum))));

        writer.WriteStringValue(name);
    }
}
