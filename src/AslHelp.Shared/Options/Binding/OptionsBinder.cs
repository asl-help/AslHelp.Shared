using AslHelp.Options;
using System;
using System.Text.Json;

namespace AslHelp.Options.Binding;

/// <summary>
///     Provides the method that binds an options document to an options type.
/// </summary>
/// <remarks>
///     A document binds with camel-case keys. An enum option reads the spellings <see cref="Choice"/> reads, and an
///     <see cref="int"/> option reads a JSON number or a <c>"0x"</c> hex string.
/// </remarks>
public static class OptionsBinder
{
    // Holds the serializer options every document binds with. The schema exporter reads them too, so the schema and
    // the binder spell keys the same way.
    internal static JsonSerializerOptions Options { get; } = CreateOptions();

    /// <summary>
    ///     Binds a parsed document to an options type.
    /// </summary>
    /// <typeparam name="T">The options type the document binds to.</typeparam>
    /// <param name="root">The document to bind.</param>
    /// <param name="envelope">The keys the document adds around the type at its root, such as <c>$schema</c>.</param>
    /// <returns>
    ///     The bound options, or <see langword="null"/> when the document is <c>null</c>.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="envelope"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="JsonException">
    ///     The document has a key no member takes.
    ///     <para>-or-</para>
    ///     The document has a value its member doesn't take, such as a spelling no member of an enum has.
    /// </exception>
    /// <remarks>
    ///     Every key, every choice and every whole number is checked before the document binds, so a typo in a hand edit
    ///     fails with its path instead of binding to nothing.
    /// </remarks>
    public static T? Deserialize<T>(JsonElement root, params string[] envelope)
    {
        ArgumentNullException.ThrowIfNull(envelope);

        OptionsValidator.ValidateKeys(root, typeof(T), envelope);

        return root.Deserialize<T>(Options);
    }

    private static JsonSerializerOptions CreateOptions()
    {
        JsonSerializerOptions options = new()
        {
            AllowTrailingCommas = true,
            Converters = { new ChoiceConverterFactory(), new HexNumberConverter() },
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            ReadCommentHandling = JsonCommentHandling.Skip,
        };

        // Makes the options read-only so no consumer can change the shared grammar, filling in the resolver the
        // serializer requires before it freezes.
        options.MakeReadOnly(populateMissingResolver: true);

        return options;
    }
}
