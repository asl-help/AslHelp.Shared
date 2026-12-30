using AslHelp.Options.Reading;
using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Text;
using System.Text.Json;

namespace AslHelp.Options;

/// <summary>
///     Represents 1 source of a read, such as a document, command line arguments or an instance of the options type.
/// </summary>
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
    ///     Gets the name of the source, such as a file name or <c>command line</c>.
    /// </summary>
    public string Origin { get; }

    internal JsonElement Element { get; private init; }

    internal object? Instance { get; private init; }

    internal OptionsSourceKind Kind { get; }

    internal IReadOnlyList<KeyValuePair<string, string?>> Pairs { get; private init; } = [];

    // The offset in `Utf8` of the first unpaired surrogate in the text, or -1.
    internal int UnpairedSurrogateAt { get; private init; } = -1;

    internal byte[]? Utf8 { get; private init; }

    /// <summary>
    ///     Creates a source from the text of a JSONC document.
    /// </summary>
    /// <param name="json">The text of the document.</param>
    /// <param name="origin">The name of the document, such as its file name.</param>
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

        // Leaves out a byte order mark, because it isn't valid JSON.
        string text = json.Length > 0 && json[0] == '\uFEFF' ? json[1..] : json;

        // Looks for an unpaired surrogate here, because the encoder replaces it.
        int unpaired = TextChecks.FindUnpairedSurrogate(text);
        int unpairedAt = unpaired < 0 ? -1 : Utf8Length(text, unpaired);

        return new(origin, OptionsSourceKind.Json) { Utf8 = Encoding.UTF8.GetBytes(text), UnpairedSurrogateAt = unpairedAt };
    }

    /// <summary>
    ///     Creates a source from the UTF-8 bytes of a JSONC document.
    /// </summary>
    /// <param name="utf8Json">The UTF-8 bytes of the document, with or without a byte order mark.</param>
    /// <param name="origin">The name of the document, such as its file name.</param>
    /// <returns>
    ///     The source, with a copy of the bytes.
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

    /// <summary>
    ///     Creates a source from a parsed document.
    /// </summary>
    /// <param name="document">The parsed document.</param>
    /// <param name="origin">The name of the document, such as its file name.</param>
    /// <returns>
    ///     The source, with a copy of the document. Its problems don't have a line or a column.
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
    ///     The keys from the root, such as <c>log:level</c>, with the text of each value. A <see langword="null"/> text
    ///     stands for a <see langword="null"/> value.
    /// </param>
    /// <param name="origin">The name of the source, such as <c>command line</c>.</param>
    /// <returns>
    ///     The source. Its problems don't have a line or a column.
    /// </returns>
    /// <exception cref="ArgumentException">
    ///     A key in <paramref name="values"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="values"/> or <paramref name="origin"/> is <see langword="null"/>.
    /// </exception>
    /// <remarks>
    ///     Repeat a key to add items to a flags enum or to a list of single values, such as numbers or strings.
    ///     A text that is a JSON array, such as <c>["a", "b"]</c>, adds each of its items to such a list.
    ///     A <see cref="bool"/> is <c>true</c> or <c>false</c> in any ASCII letter case.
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
    ///     Creates a source from the members of an instance that are set.
    /// </summary>
    /// <param name="instance">
    ///     An instance of the options type, or of 1 of the types in a read of several types. A <see langword="null"/>
    ///     member isn't set.
    /// </param>
    /// <param name="origin">The name of the source, such as <c>command line</c>.</param>
    /// <returns>
    ///     The source. Its problems don't have a line or a column.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="instance"/> or <paramref name="origin"/> is <see langword="null"/>.
    /// </exception>
    /// <remarks>
    ///     A read throws an <see cref="InvalidOperationException"/> for a member of a value type that isn't nullable,
    ///     such as an <see cref="int"/>.
    ///     It also throws for a getter-only list or dictionary that starts with items on a new instance.
    ///     An empty list is set and replaces the list of an earlier source. Declare the member as <c>List&lt;T&gt;?</c>
    ///     and leave it <see langword="null"/> to keep that list.
    ///     A struct collection at its default, such as <c>default(ImmutableArray&lt;T&gt;)</c>, isn't set.
    ///     A value without a JSON form, such as <see cref="double.NaN"/>, is a problem of the source.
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

    internal static OptionsSource FromUtf8(
        ReadOnlySpan<byte> utf8Json,
        string origin)
    {
        ArgumentNullException.ThrowIfNull(origin);

        var bytes = utf8Json.StartsWith(Utf8Bom) ? utf8Json[Utf8Bom.Length..] : utf8Json;
        return new(origin, OptionsSourceKind.Json) { Utf8 = bytes.ToArray() };
    }

    private static unsafe int Utf8Length(
        string text,
        int length)
    {
        fixed (char* chars = text)
        {
            return Encoding.UTF8.GetByteCount(chars, length);
        }
    }
}

internal enum OptionsSourceKind
{
    Json,
    Element,
    Text,
    Object,
}
