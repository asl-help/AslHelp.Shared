using System;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace AslHelp.Options.Json;

/// <summary>
///     Binds an <see cref="nint"/> from the plain number the pass writes, as a value and as a dictionary key.
/// </summary>
/// <remarks>
///     System.Text.Json doesn't have a converter for native integers. The pass has checked the range of the process
///     already.
/// </remarks>
internal sealed class NativeIntegerConverter : JsonConverter<nint>
{
    public override nint Read(
        ref Utf8JsonReader reader,
        Type typeToConvert,
        JsonSerializerOptions options)
    {
        return checked((nint)reader.GetInt64());
    }

    public override void Write(
        Utf8JsonWriter writer,
        nint value,
        JsonSerializerOptions options)
    {
        writer.WriteNumberValue(value);
    }

    public override nint ReadAsPropertyName(
        ref Utf8JsonReader reader,
        Type typeToConvert,
        JsonSerializerOptions options)
    {
        return checked((nint)long.Parse(reader.GetString()!, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture));
    }

    public override void WriteAsPropertyName(
        Utf8JsonWriter writer,
        nint value,
        JsonSerializerOptions options)
    {
        writer.WritePropertyName(((long)value).ToString(CultureInfo.InvariantCulture));
    }
}

/// <summary>
///     Binds an <see cref="nuint"/> from the plain number the pass writes, as a value and as a dictionary key.
/// </summary>
internal sealed class NativeUnsignedIntegerConverter : JsonConverter<nuint>
{
    public override nuint Read(
        ref Utf8JsonReader reader,
        Type typeToConvert,
        JsonSerializerOptions options)
    {
        return checked((nuint)reader.GetUInt64());
    }

    public override void Write(
        Utf8JsonWriter writer,
        nuint value,
        JsonSerializerOptions options)
    {
        writer.WriteNumberValue(value);
    }

    public override nuint ReadAsPropertyName(
        ref Utf8JsonReader reader,
        Type typeToConvert,
        JsonSerializerOptions options)
    {
        return checked((nuint)ulong.Parse(reader.GetString()!, NumberStyles.None, CultureInfo.InvariantCulture));
    }

    public override void WriteAsPropertyName(
        Utf8JsonWriter writer,
        nuint value,
        JsonSerializerOptions options)
    {
        writer.WritePropertyName(((ulong)value).ToString(CultureInfo.InvariantCulture));
    }
}
