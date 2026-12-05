using AslHelp.Options.Reading;
using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Text;
using System.Text.Json;

namespace AslHelp.Options;

/// <summary>
///     Represents one layer of a read: a JSONC document, text values as a command line gives them, or the set members of
///     an instance.
/// </summary>
/// <remarks>
///     <see cref="OptionsReader.Read{T}(OptionsSource, OptionsSource[])"/> merges the sources in the order given, so a
///     later source overrides an earlier one. A section merges member by member and a dictionary entry by entry, while
///     every other value is replaced whole. The reader only checks the value that wins.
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
    ///     Gets the name errors give for the source, such as a file name or <c>command line</c>.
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
    /// <param name="json">The text of the document.</param>
    /// <param name="origin">The name of the document in errors, such as its file name.</param>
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

        // Half of a surrogate pair has no UTF-8 form, so the encoder would replace it without a trace.
        int unpaired = TextChecks.FindUnpairedSurrogate(text);
        int unpairedAt = unpaired < 0 ? -1 : Utf8Length(text, unpaired);

        return new(origin, OptionsSourceKind.Json) { Utf8 = Encoding.UTF8.GetBytes(text), UnpairedSurrogateAt = unpairedAt };
    }

    /// <summary>
    ///     Creates a source from the UTF-8 bytes of a JSONC document.
    /// </summary>
    /// <param name="utf8Json">The UTF-8 bytes of the document, with or without a byte order mark.</param>
    /// <param name="origin">The name of the document in errors, such as its file name.</param>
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
    /// <param name="document">The document, as parsed by the caller.</param>
    /// <param name="origin">The name of the document in errors.</param>
    /// <returns>
    ///     The source, with its own copy of the element. Its errors have no line and column.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="origin"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="ArgumentException">
    ///     <paramref name="document"/> is <see langword="default"/>.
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
    ///     Creates a source from keys and text values, as a command line gives them.
    /// </summary>
    /// <param name="values">
    ///     The pairs, each with a colon key from the root such as <c>log:level</c>, and the text the member it reaches
    ///     converts, or <see langword="null"/> for a JSON <see langword="null"/>. A key given again adds an item to a list
    ///     or a flags enum.
    /// </param>
    /// <param name="origin">The name of the source in errors, such as <c>command line</c>.</param>
    /// <returns>
    ///     The source. Its errors have no line and column.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="values"/> or <paramref name="origin"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="ArgumentException">
    ///     A key of <paramref name="values"/> is <see langword="null"/>.
    /// </exception>
    /// <remarks>
    ///     For a list of single values, such as numbers or strings, a text that is a JSON array such as <c>["a", "b"]</c>
    ///     adds its items. Any other text is 1 item. A <see cref="bool"/> takes <c>true</c> or <c>false</c> in any ASCII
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
    ///     Creates a source from the members of an instance that are set.
    /// </summary>
    /// <param name="instance">
    ///     The instance, of the options type a read binds or one of the types of a read of several types. A member is set
    ///     when it isn't <see langword="null"/>, also when it's an empty list or dictionary.
    /// </param>
    /// <param name="origin">The name of the source in errors, such as <c>command line</c>.</param>
    /// <returns>
    ///     The source. Its errors have no line and column.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="instance"/> or <paramref name="origin"/> is <see langword="null"/>.
    /// </exception>
    /// <remarks>
    ///     The set value of a member that can't be <see langword="null"/>, such as an <see cref="int"/>, can't be told
    ///     from its default, so the read throws an <see cref="InvalidOperationException"/> for a type with such a
    ///     member. It does the same for a getter-only list or dictionary that has items on a new instance, because
    ///     those can't be told from set items. A value without a JSON form, such as <see cref="double.NaN"/>, is an
    ///     error of the source. An empty list replaces the list of an earlier source. Declare a list member as
    ///     <c>List&lt;T&gt;?</c> to leave it unset with <see langword="null"/>. A struct collection at its default, such as
    ///     <c>default(ImmutableArray&lt;T&gt;)</c>, doesn't have items to enumerate, so it isn't set either.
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
///     The kinds of <see cref="OptionsSource"/>.
/// </summary>
internal enum OptionsSourceKind
{
    Json,
    Element,
    Text,
    Object,
}
