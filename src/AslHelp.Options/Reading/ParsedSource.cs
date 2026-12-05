using System.Text.Json;

namespace AslHelp.Options.Reading;

/// <summary>
///     A source parsed for the check.
///     Its document is null for an element the caller passed.
///     Its bytes are null for a source without positions.
/// </summary>
internal readonly record struct ParsedSource(
    JsonDocument? Document,
    JsonElement Element,
    byte[]? Utf8)
{
    /// <summary>
    ///     Whether the source is JSON, which a source with a syntax error isn't.
    /// </summary>
    public bool IsParsed => Document is not null || Element.ValueKind != JsonValueKind.Undefined;

    public JsonElement Root => Document?.RootElement ?? Element;
}
