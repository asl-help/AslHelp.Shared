using AslHelp.Options.Reading;
using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Text;
using System.Text.Json;

namespace AslHelp.Options;

/// <summary>
///     Represents 1 layer of a read, which is a JSONC document, text values such as command line arguments, or the set
///     members of an instance.
/// </summary>
/// <remarks>
///     <see cref="OptionsReader.Read{T}(OptionsSource, OptionsSource[])"/> merges the sources in the order given, so a
///     later source overrides an earlier source.
/// </remarks>
public sealed class OptionsSource
{
    private static ReadOnlySpan<byte> Utf8Bom => [0xEF, 0xBB, 0xBF];

    private OptionsSource(
        string origin,
        OptionsSourceKind kind)
    {
        Origin = origin;
        Kind = kind;
    }

    /// <summary>
    ///     Gets the source name that errors contain, such as a file name or <c>command line</c>.
    /// </summary>
    public string Origin { get; }

    internal JsonElement Element { get; private init; }

    internal object? Instance { get; private init; }

    internal OptionsSourceKind Kind { get; }

    internal IReadOnlyList<KeyValuePair<string, string?>> Pairs { get; private init; } = [];

    // The offset in Utf8 of the first half of a surrogate pair in the text the source was created from, or -1.
    internal int UnpairedSurrogateAt { get; private init; } = -1;

    internal byte[]? Utf8 { get; private init; }

    /// <summary>
    ///     Creates a source from the text of a JSONC document.
    /// </summary>
    /// <param name="json">The document text.</param>
    /// <param name="origin">The document name that errors contain, such as its file name.</param>
    /// <returns>
    ///     The source.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="json"/> or <paramref name="origin"/> is <see langword="null"/>.
    /// </exception>
    public static OptionsSource Json(
        string json,
        string origin)
    {
        ArgumentNullException.ThrowIfNull(json);
        ArgumentNullException.ThrowIfNull(origin);

        // A byte order mark read into the text with the file is left out, as it is from bytes.
        string text = json.Length > 0 && json[0] == '\uFEFF' ? json[1..] : json;

        // Half of a surrogate pair doesn't have a UTF-8 form, so the encoder would replace it without a trace.
        int unpaired = TextChecks.FindUnpairedSurrogate(text);
        int unpairedAt = unpaired < 0 ? -1 : Utf8Length(text, unpaired);

        return new(origin, OptionsSourceKind.Json) { Utf8 = Encoding.UTF8.GetBytes(text), UnpairedSurrogateAt = unpairedAt };
    }

    /// <summary>
    ///     Creates a source from a JSONC document as UTF-8 bytes.
    /// </summary>
    /// <param name="utf8Json">The document as UTF-8 bytes, with or without a byte order mark.</param>
    /// <param name="origin">The document name that errors contain, such as its file name.</param>
    /// <returns>
    ///     The source, with its own copy of the bytes.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="origin"/> is <see langword="null"/>.
    /// </exception>
    public static OptionsSource Json(
        ReadOnlyMemory<byte> utf8Json,
        string origin)
    {
        return FromUtf8(utf8Json.Span, origin);
    }

    // Copies the bytes once, without a byte order mark.
    internal static OptionsSource FromUtf8(
        ReadOnlySpan<byte> utf8Json,
        string origin)
    {
        ArgumentNullException.ThrowIfNull(origin);

        var bytes = utf8Json.StartsWith(Utf8Bom) ? utf8Json[Utf8Bom.Length..] : utf8Json;
        return new(origin, OptionsSourceKind.Json) { Utf8 = bytes.ToArray() };
    }

    // Returns the number of UTF-8 bytes of the first characters of a text.
    private static unsafe int Utf8Length(
        string text,
        int length)
    {
        fixed (char* chars = text)
        {
            return Encoding.UTF8.GetByteCount(chars, length);
        }
    }

    /// <summary>
    ///     Creates a source from a parsed document.
    /// </summary>
    /// <param name="document">The parsed document.</param>
    /// <param name="origin">The document name that errors contain.</param>
    /// <returns>
    ///     The source, with its own copy of the element. Errors from this source don't contain a line and column.
    /// </returns>
    /// <exception cref="ArgumentException">
    ///     <paramref name="document"/> is <see langword="default"/>.
    /// </exception>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="origin"/> is <see langword="null"/>.
    /// </exception>
    public static OptionsSource Json(
        JsonElement document,
        string origin)
    {
        ArgumentNullException.ThrowIfNull(origin);

        if (document.ValueKind == JsonValueKind.Undefined)
        {
            throw new ArgumentException(SR.DefaultElement, nameof(document));
        }

        return new(origin, OptionsSourceKind.Element) { Element = document.Clone() };
    }

    /// <summary>
    ///     Creates a source from keys and text values, such as command line arguments.
    /// </summary>
    /// <param name="values">
    ///     Pairs of a colon key from the root, such as <c>log:level</c>, and the text for the member at that key. A
    ///     <see langword="null"/> text reads as JSON <see langword="null"/>. A repeated key adds an item to a list or a
    ///     flags enum.
    /// </param>
    /// <param name="origin">The source name that errors contain, such as <c>command line</c>.</param>
    /// <returns>
    ///     The source. Errors from this source don't contain a line and column.
    /// </returns>
    /// <exception cref="ArgumentException">
    ///     A key in <paramref name="values"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="values"/> or <paramref name="origin"/> is <see langword="null"/>.
    /// </exception>
    /// <remarks>
    ///     For a list of single values, such as numbers or strings, a JSON array text such as <c>["a", "b"]</c> adds its
    ///     items, while any other text adds 1 item. A <see cref="bool"/> takes <c>true</c> or <c>false</c> in any ASCII
    ///     letter case.
    /// </remarks>
    public static OptionsSource Text(
        IEnumerable<KeyValuePair<string, string?>> values,
        string origin)
    {
        ArgumentNullException.ThrowIfNull(values);
        ArgumentNullException.ThrowIfNull(origin);

        KeyValuePair<string, string?>[] pairs = [.. values];

        if (pairs.Any(static pair => pair.Key is null))
        {
            throw new ArgumentException(SR.TextKeyNull, nameof(values));
        }

        return new(origin, OptionsSourceKind.Text) { Pairs = pairs };
    }

    /// <summary>
    ///     Creates a source from the set members of an instance.
    /// </summary>
    /// <param name="instance">
    ///     An instance of the options type, or of 1 of the types in a read of several types. A member is set when it
    ///     isn't <see langword="null"/>, even when it's an empty list or dictionary.
    /// </param>
    /// <param name="origin">The source name that errors contain, such as <c>command line</c>.</param>
    /// <returns>
    ///     The source. Errors from this source don't contain a line and column.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="instance"/> or <paramref name="origin"/> is <see langword="null"/>.
    /// </exception>
    /// <remarks>
    ///     The read throws an <see cref="InvalidOperationException"/> for a type with a member that can't be
    ///     <see langword="null"/>, such as an <see cref="int"/>, because its default can't be told apart from a set
    ///     value. It also throws for a getter-only list or dictionary that starts with items on a new instance, because
    ///     those items can't be told apart from set items. A value without a JSON form, such as
    ///     <see cref="double.NaN"/>, is an error in the source. Declare a list member as <c>List&lt;T&gt;?</c> to leave it
    ///     unset with <see langword="null"/>, because an empty list replaces the list of an earlier source. A struct
    ///     collection at its default, such as <c>default(ImmutableArray&lt;T&gt;)</c>, isn't set either, because it
    ///     doesn't have items to enumerate.
    /// </remarks>
    [SuppressMessage(
        "Naming",
        "CA1720:Identifiers should not contain type names",
        Justification = "Object is the kind of source, as Json and Text are.")]
    public static OptionsSource Object(
        object instance,
        string origin)
    {
        ArgumentNullException.ThrowIfNull(instance);
        ArgumentNullException.ThrowIfNull(origin);

        return new(origin, OptionsSourceKind.Object) { Instance = instance };
    }
}

/// <summary>
///     Specifies the kind of an <see cref="OptionsSource"/>.
/// </summary>
internal enum OptionsSourceKind
{
    Json,
    Element,
    Text,
    Object,
}
