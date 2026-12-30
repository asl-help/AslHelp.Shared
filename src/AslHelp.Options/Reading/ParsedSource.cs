using System.Text.Json;

namespace AslHelp.Options.Reading;

/// <summary>
///     Represents a parsed source, without a <see cref="Document"/> for an element from the caller and without
///     <see cref="Utf8"/> for a source without positions.
/// </summary>
internal readonly record struct ParsedSource(
    JsonDocument? Document,
    JsonElement Element,
    byte[]? Utf8)
{
    /// <summary>
    ///     Gets a value indicating whether the source parsed as JSON.
    /// </summary>
    public bool IsParsed => Document is not null || Element.ValueKind != JsonValueKind.Undefined;

    public JsonElement Root => Document?.RootElement ?? Element;
}
