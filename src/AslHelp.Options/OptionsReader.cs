using AslHelp.Options.Contracts;
using AslHelp.Options.Errors;
using AslHelp.Options.Json;
using AslHelp.Options.Reading;
using AslHelp.Options.Reading.Checks;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

namespace AslHelp.Options;

/// <summary>
///     Provides methods that read options documents into an options type and return every problem as a value.
/// </summary>
/// <remarks>
///     <para>
///         Under <see cref="OptionsReaderSettings.Default"/>, a document is JSON with comments and trailing commas. A key
///         fails at every depth unless it matches the camel case member name or the name from
///         <see cref="System.Text.Json.Serialization.JsonPropertyNameAttribute"/> exactly. A key such as
///         <c>"output:kind"</c> sets <c>kind</c> in the section <c>output</c>. Other settings change these rules as
///         <see cref="OptionsReaderSettings(JsonSerializerOptions)"/> describes.
///     </para>
///     <para>
///         The reader checks every source before it binds, so a failed read returns all problems at once in an
///         <see cref="OptionsErrors"/>, each with its path, its origin and, for JSON text or bytes, its line and column.
///         The methods only throw for invalid arguments and invalid declarations in the options type, never for the
///         content of a source. An exception from code in the options type, such as a setter, a converter, a validation
///         attribute or <see cref="System.ComponentModel.DataAnnotations.IValidatableObject.Validate"/>, isn't caught.
///     </para>
/// </remarks>
public static class OptionsReader
{
    /// <summary>
    ///     Reads a JSONC document into an options type.
    /// </summary>
    /// <typeparam name="T">The options type.</typeparam>
    /// <param name="json">The document text.</param>
    /// <param name="origin">The document name that errors contain, such as its file name.</param>
    /// <returns>
    ///     The bound value on success; or an <see cref="OptionsErrors"/> with every problem in the document on failure.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="json"/> or <paramref name="origin"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     <typeparamref name="T"/> or a type it reaches has an invalid declaration.
    /// </exception>
    public static Result<T> Read<T>(
        string json,
        string origin)
    {
        return Read<T>(json, origin, OptionsReaderSettings.Default);
    }

    /// <summary>
    ///     Reads a JSONC document into an options type with the given settings.
    /// </summary>
    /// <typeparam name="T">The options type.</typeparam>
    /// <param name="json">The document text.</param>
    /// <param name="origin">The document name that errors contain, such as its file name.</param>
    /// <param name="settings">The settings to read with.</param>
    /// <returns>
    ///     The bound value on success; or an <see cref="OptionsErrors"/> with every problem in the document on failure.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="json"/>, <paramref name="origin"/> or <paramref name="settings"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     <typeparamref name="T"/> or a type it reaches has an invalid declaration.
    /// </exception>
    public static Result<T> Read<T>(
        string json,
        string origin,
        OptionsReaderSettings settings)
    {
        return Read<T>(settings, OptionsSource.Json(json, origin));
    }

    /// <summary>
    ///     Reads a JSONC document given as UTF-8 bytes into an options type.
    /// </summary>
    /// <typeparam name="T">The options type.</typeparam>
    /// <param name="utf8Json">The document as UTF-8 bytes, with or without a byte order mark.</param>
    /// <param name="origin">The document name that errors contain, such as its file name.</param>
    /// <returns>
    ///     The bound value on success; or an <see cref="OptionsErrors"/> with every problem in the document on failure.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="origin"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     <typeparamref name="T"/> or a type it reaches has an invalid declaration.
    /// </exception>
    public static Result<T> Read<T>(
        ReadOnlySpan<byte> utf8Json,
        string origin)
    {
        return Read<T>(utf8Json, origin, OptionsReaderSettings.Default);
    }

    /// <summary>
    ///     Reads a JSONC document given as UTF-8 bytes into an options type with the given settings.
    /// </summary>
    /// <typeparam name="T">The options type.</typeparam>
    /// <param name="utf8Json">The document as UTF-8 bytes, with or without a byte order mark.</param>
    /// <param name="origin">The document name that errors contain, such as its file name.</param>
    /// <param name="settings">The settings to read with.</param>
    /// <returns>
    ///     The bound value on success; or an <see cref="OptionsErrors"/> with every problem in the document on failure.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="origin"/> or <paramref name="settings"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     <typeparamref name="T"/> or a type it reaches has an invalid declaration.
    /// </exception>
    public static Result<T> Read<T>(
        ReadOnlySpan<byte> utf8Json,
        string origin,
        OptionsReaderSettings settings)
    {
        return Read<T>(settings, OptionsSource.FromUtf8(utf8Json, origin));
    }

    /// <summary>
    ///     Reads a parsed document into an options type.
    /// </summary>
    /// <typeparam name="T">The options type.</typeparam>
    /// <param name="document">The parsed document.</param>
    /// <param name="origin">The document name that errors contain.</param>
    /// <returns>
    ///     The bound value on success; or an <see cref="OptionsErrors"/> with every problem in the document on failure,
    ///     without line and column because a <see cref="JsonElement"/> doesn't keep its position in the source text.
    /// </returns>
    /// <exception cref="ArgumentException">
    ///     <paramref name="document"/> is <see langword="default"/>.
    /// </exception>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="origin"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     <typeparamref name="T"/> or a type it reaches has an invalid declaration.
    /// </exception>
    public static Result<T> Read<T>(
        JsonElement document,
        string origin)
    {
        return Read<T>(document, origin, OptionsReaderSettings.Default);
    }

    /// <summary>
    ///     Reads a parsed document into an options type with the given settings.
    /// </summary>
    /// <typeparam name="T">The options type.</typeparam>
    /// <param name="document">The parsed document.</param>
    /// <param name="origin">The document name that errors contain.</param>
    /// <param name="settings">The settings to read with.</param>
    /// <returns>
    ///     The bound value on success; or an <see cref="OptionsErrors"/> with every problem in the document on failure,
    ///     without line and column because a <see cref="JsonElement"/> doesn't keep its position in the source text.
    /// </returns>
    /// <exception cref="ArgumentException">
    ///     <paramref name="document"/> is <see langword="default"/>.
    /// </exception>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="origin"/> or <paramref name="settings"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     <typeparamref name="T"/> or a type it reaches has an invalid declaration.
    /// </exception>
    public static Result<T> Read<T>(
        JsonElement document,
        string origin,
        OptionsReaderSettings settings)
    {
        return Read<T>(settings, OptionsSource.Json(document, origin));
    }

    /// <summary>
    ///     Reads a base source and overrides into an options type, where each override takes precedence over the
    ///     sources before it.
    /// </summary>
    /// <typeparam name="T">The options type.</typeparam>
    /// <param name="source">The base source.</param>
    /// <param name="overrides">The sources that override the base. Each also overrides the sources before it.</param>
    /// <returns>
    ///     The bound value on success; or an <see cref="OptionsErrors"/> with every problem in every source on failure,
    ///     ordered by source and then by position in the source.
    /// </returns>
    /// <exception cref="ArgumentException">
    ///     <paramref name="overrides"/> contains <see langword="null"/>, or an object source contains an instance of a
    ///     type other than <typeparamref name="T"/>.
    /// </exception>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="source"/> or <paramref name="overrides"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     <typeparamref name="T"/> or a type it reaches has an invalid declaration, or the type of an object source
    ///     has a member whose unset state can't be detected, as <see cref="OptionsSource.Object(object, string)"/>
    ///     describes.
    /// </exception>
    /// <remarks>
    ///     <inheritdoc cref="Read{T}(OptionsReaderSettings, OptionsSource, OptionsSource[])" path="/remarks/node()"/>
    /// </remarks>
    public static Result<T> Read<T>(
        OptionsSource source,
        params OptionsSource[] overrides)
    {
        return Read<T>(OptionsReaderSettings.Default, source, overrides);
    }

    /// <summary>
    ///     Reads a base source and overrides into an options type with the given settings, where each override takes
    ///     precedence over the sources before it.
    /// </summary>
    /// <typeparam name="T">The options type.</typeparam>
    /// <param name="settings">The settings to read with.</param>
    /// <param name="source">The base source.</param>
    /// <param name="overrides">The sources that override the base. Each also overrides the sources before it.</param>
    /// <returns>
    ///     The bound value on success; or an <see cref="OptionsErrors"/> with every problem in every source on failure,
    ///     ordered by source and then by position in the source.
    /// </returns>
    /// <exception cref="ArgumentException">
    ///     <paramref name="overrides"/> contains <see langword="null"/>, or an object source contains an instance of a
    ///     type other than <typeparamref name="T"/>.
    /// </exception>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="settings"/>, <paramref name="source"/> or <paramref name="overrides"/> is
    ///     <see langword="null"/>.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     <typeparamref name="T"/> or a type it reaches has an invalid declaration, or the type of an object source
    ///     has a member whose unset state can't be detected, as <see cref="OptionsSource.Object(object, string)"/>
    ///     describes.
    /// </exception>
    /// <remarks>
    ///     Sections merge member by member and dictionaries entry by entry, but any other value is replaced whole, even
    ///     by <see langword="null"/>. The reader checks required members and the rules between members on the merged
    ///     result and skips a value that a later source replaces.
    /// </remarks>
    public static Result<T> Read<T>(
        OptionsReaderSettings settings,
        OptionsSource source,
        params OptionsSource[] overrides)
    {
        ArgumentNullException.ThrowIfNull(settings);

        var sources = Layers(source, overrides);
        var contract = RootContract.Get(typeof(T), settings);
        byte[]? normalized = Check(contract, sources, settings, places: null, out var errors);

        return errors is null ? Bind<T>(contract, normalized!, sources) : OptionsErrors.Create(errors);
    }

    /// <summary>
    ///     Reads a base source and overrides into an options type with the given settings, then runs a check on the bound
    ///     value.
    /// </summary>
    /// <typeparam name="T">The options type.</typeparam>
    /// <param name="settings">The settings to read with.</param>
    /// <param name="check">
    ///     The check to run on the bound value. It returns an error for each problem, such as an error from
    ///     <see cref="OptionsError.Create(string, string)"/>, or an empty sequence when the value is valid.
    /// </param>
    /// <param name="source">The base source.</param>
    /// <param name="overrides">The sources that override the base. Each also overrides the sources before it.</param>
    /// <returns>
    ///     The bound value on success; or an <see cref="OptionsErrors"/> on failure, with every problem in every source
    ///     or, when the sources read, the errors from <paramref name="check"/> in the order it returns them. Each error
    ///     from <paramref name="check"/> contains the origin of the source that last set the value at its path, plus line
    ///     and column for JSON text or bytes.
    /// </returns>
    /// <exception cref="ArgumentException">
    ///     <paramref name="overrides"/> contains <see langword="null"/>, or an object source contains an instance of a
    ///     type other than <typeparamref name="T"/>.
    /// </exception>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="settings"/>, <paramref name="check"/>, <paramref name="source"/> or
    ///     <paramref name="overrides"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     <typeparamref name="T"/> or a type it reaches has an invalid declaration, or the type of an object source
    ///     has a member whose unset state can't be detected, as <see cref="OptionsSource.Object(object, string)"/>
    ///     describes.
    /// </exception>
    /// <remarks>
    ///     <para>
    ///         <inheritdoc cref="Read{T}(OptionsReaderSettings, OptionsSource, OptionsSource[])" path="/remarks/node()"/>
    ///     </para>
    ///     <para>
    ///         The check only runs when the sources read without a problem. Write a path in an error from the check in
    ///         the form of <see cref="OptionsError.Path"/>, with the keys that a document writes under the settings,
    ///         such as <c>targets[0].size</c>.
    ///     </para>
    ///     <para>
    ///         An error at a path that no source sets is placed like a missing option: at the nearest object around the
    ///         path when there's 1 source, or with the origins of every source when there are several. An error that
    ///         already contains an origin or a line keeps its own place.
    ///     </para>
    ///     <para>
    ///         When the check returns an error, the read checks the sources a second time to find the place of each
    ///         path. That second pass runs the converters, validation attributes and
    ///         <see cref="System.ComponentModel.DataAnnotations.IValidatableObject.Validate"/> of the options type again.
    ///     </para>
    /// </remarks>
    public static Result<T> Read<T>(
        OptionsReaderSettings settings,
        Func<T, IEnumerable<OptionsError>> check,
        OptionsSource source,
        params OptionsSource[] overrides)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(check);

        var sources = Layers(source, overrides);
        var contract = RootContract.Get(typeof(T), settings);
        byte[]? normalized = Check(contract, sources, settings, places: null, out var errors);

        if (errors is not null)
        {
            return OptionsErrors.Create(errors);
        }

        var result = Bind<T>(contract, normalized!, sources);

        if (!result.TryUnwrap(out var value))
        {
            return result;
        }

        List<OptionsError> checkErrors = [.. check(value)];

        if (checkErrors.Count == 0)
        {
            return result;
        }

        // Checks the sources a second time to find the place of each path, because only a failed check needs them.
        Dictionary<string, Anchor> places = [];
        _ = Check(contract, sources, settings, places, out _);

        return OptionsErrors.Create(ErrorPlacer.PlaceChecked(checkErrors, places, sources, settings));
    }

    /// <summary>
    ///     Reads a base source and overrides into several options types that share the root object. Each type takes the
    ///     root keys it declares.
    /// </summary>
    /// <param name="types">
    ///     The options types. Each has to be an object without a <c>[JsonExtensionData]</c> member. 2 types can't
    ///     declare the same root key.
    /// </param>
    /// <param name="source">The base source.</param>
    /// <param name="overrides">The sources that override the base. Each also overrides the sources before it.</param>
    /// <returns>
    ///     A value for each type, in the order of <paramref name="types"/>, on success; or an <see cref="OptionsErrors"/>
    ///     with every problem in every source on failure. A root key that none of the types declares is an error that
    ///     lists the keys of every type, unless every type drops unknown keys.
    /// </returns>
    /// <exception cref="ArgumentException">
    ///     <paramref name="types"/> is empty or contains <see langword="null"/>, <paramref name="overrides"/> contains
    ///     <see langword="null"/>, or an object source contains an instance of a type that isn't in
    ///     <paramref name="types"/>.
    /// </exception>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="types"/>, <paramref name="source"/> or <paramref name="overrides"/> is
    ///     <see langword="null"/>.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     A type has an invalid declaration or the types can't share the root object.
    /// </exception>
    public static Result<IReadOnlyList<object>> Read(
        IReadOnlyList<Type> types,
        OptionsSource source,
        params OptionsSource[] overrides)
    {
        return Read(OptionsReaderSettings.Default, types, source, overrides);
    }

    /// <summary>
    ///     Reads a base source and overrides into several options types that share the root object with the given
    ///     settings. Each type takes the root keys it declares.
    /// </summary>
    /// <param name="settings">The settings to read with.</param>
    /// <param name="types">
    ///     The options types. Each has to be an object without a <c>[JsonExtensionData]</c> member. 2 types can't
    ///     declare the same root key.
    /// </param>
    /// <param name="source">The base source.</param>
    /// <param name="overrides">The sources that override the base. Each also overrides the sources before it.</param>
    /// <returns>
    ///     A value for each type, in the order of <paramref name="types"/>, on success; or an <see cref="OptionsErrors"/>
    ///     with every problem in every source on failure. A root key that none of the types declares is an error that
    ///     lists the keys of every type, unless every type drops unknown keys.
    /// </returns>
    /// <exception cref="ArgumentException">
    ///     <paramref name="types"/> is empty or contains <see langword="null"/>, <paramref name="overrides"/> contains
    ///     <see langword="null"/>, or an object source contains an instance of a type that isn't in
    ///     <paramref name="types"/>.
    /// </exception>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="settings"/>, <paramref name="types"/>, <paramref name="source"/> or
    ///     <paramref name="overrides"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     A type has an invalid declaration or the types can't share the root object.
    /// </exception>
    public static Result<IReadOnlyList<object>> Read(
        OptionsReaderSettings settings,
        IReadOnlyList<Type> types,
        OptionsSource source,
        params OptionsSource[] overrides)
    {
        ArgumentNullException.ThrowIfNull(settings);

        var sources = Layers(source, overrides);
        var contract = RootContract.Get(types, settings);
        byte[]? normalized = Check(contract, sources, settings, places: null, out var errors);

        return errors is null ? BindParts(contract, normalized!, sources, settings) : OptionsErrors.Create(errors);
    }

    // Returns the base and the overrides as one list, in source order.
    private static OptionsSource[] Layers(
        OptionsSource source,
        OptionsSource[] overrides)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(overrides);

        if (Array.IndexOf(overrides, null) >= 0)
        {
            throw new ArgumentException(SR.SourceNull, nameof(overrides));
        }

        return [source, .. overrides];
    }

    // Parses every source, checks them as one merged document and returns the normalized document, or the errors. The
    // pass fills places with the place of each path when it's given.
    private static byte[]? Check(
        RootContract contract,
        OptionsSource[] sources,
        OptionsReaderSettings settings,
        Dictionary<string, Anchor>? places,
        out List<OptionsError>? errors)
    {
        var parsed = new ParsedSource[sources.Length];
        List<(int Source, OptionsError Error)> sourceErrors = [];

        try
        {
            for (int i = 0; i < sources.Length; i++)
            {
                parsed[i] = Parse(sources[i], contract, settings, sourceErrors, i);
            }

            using MemoryStream normalized = new();
            DocumentChecker checker;
            HashSet<int> textSources = [.. Enumerable.Range(0, sources.Length).Where(i => sources[i].Kind == OptionsSourceKind.Text)];

            using (Utf8JsonWriter writer = new(normalized, settings.WriterOptions))
            {
                checker = new(writer, settings, sources.Length, textSources, places);
                checker.CheckDocument(
                    [.. parsed.Select(static source => source.IsParsed ? source.Root : (JsonElement?)null)],
                    contract.Root,
                    contract.IsNullable);
            }

            if (checker.Errors.Count == 0 && sourceErrors.Count == 0)
            {
                errors = null;
                return normalized.ToArray();
            }

            errors = ErrorPlacer.Place(checker.Errors, sourceErrors, sources, parsed, settings);
            return null;
        }
        finally
        {
            foreach (var source in parsed)
            {
                source.Document?.Dispose();
            }
        }
    }

    private static ParsedSource Parse(
        OptionsSource source,
        RootContract contract,
        OptionsReaderSettings settings,
        List<(int Source, OptionsError Error)> errors,
        int index)
    {
        switch (source.Kind)
        {
            case OptionsSourceKind.Element:
            {
                return ParseElement(source, errors, index);
            }
            case OptionsSourceKind.Text:
            {
                var (utf8, textErrors) = TextValue.ToDocument(source.Pairs, contract.Root, settings);
                errors.AddRange(textErrors.Select(error => (index, error.At(source.Origin, null, null))));

                return new(JsonDocument.Parse(utf8, settings.DocumentOptions), default, null);
            }
            case OptionsSourceKind.Object:
            {
                if (contract.FindPart(source.Instance!.GetType()) is not { Root: ObjectContract section })
                {
                    throw new ArgumentException(SR.FormatSourceInstanceType(source.Origin, TypeNames.Display(source.Instance.GetType())));
                }

                List<OptionsError> instanceErrors = [];

                if (ContractWriter.WriteSetMembers(source.Instance, section, settings, instanceErrors) is not { } utf8)
                {
                    errors.AddRange(instanceErrors.Select(error => (index, error.At(source.Origin, null, null))));
                    return default;
                }

                return new(JsonDocument.Parse(utf8, settings.DocumentOptions), default, null);
            }
            default:
            {
                return ParseJson(source, settings, errors, index);
            }
        }
    }

    private static ParsedSource ParseJson(
        OptionsSource source,
        OptionsReaderSettings settings,
        List<(int Source, OptionsError Error)> errors,
        int index)
    {
        byte[] utf8 = source.Utf8!;

        if (source.UnpairedSurrogateAt >= 0)
        {
            var (line, column) = SourcePositions.ToLineAndColumn(utf8, source.UnpairedSurrogateAt);
            errors.Add((index, OptionsError.Syntax("", SR.UnpairedSurrogate).At(source.Origin, line, column)));

            return default;
        }

        int invalidAt = TextChecks.FindInvalidUtf8(utf8);

        if (invalidAt >= 0)
        {
            var (line, column) = SourcePositions.ToLineAndColumn(utf8, invalidAt);
            errors.Add((index, OptionsError.Syntax("", SR.InvalidUtf8).At(source.Origin, line, column)));

            return default;
        }

        JsonDocument document;

        try
        {
            document = JsonDocument.Parse(utf8, settings.DocumentOptions);
        }
        catch (JsonException exception)
        {
            if (TextChecks.FindTooDeep(utf8, settings, settings.ReaderMaxDepth) is var (offset, path))
            {
                var (deepLine, deepColumn) = SourcePositions.ToLineAndColumn(utf8, offset);
                var tooDeep = OptionsError.TooDeep(path.ToString(), settings.MaxDepth);
                errors.Add((index, tooDeep.At(source.Origin, deepLine, deepColumn)));

                return default;
            }

            var (line, column) = SourcePositions.FromException(utf8, exception.LineNumber ?? 0, exception.BytePositionInLine ?? 0);
            errors.Add((index, OptionsError.Syntax("", StjErrors.WithoutPosition(exception.Message)).At(source.Origin, line, column)));

            return default;
        }

        if (TextChecks.FindUnpairedSurrogates(utf8) is { } unpaired)
        {
            document.Dispose();
            AddUnpairedSurrogates(unpaired, utf8, source.Origin, errors, index);

            return default;
        }

        return new(document, default, utf8);
    }

    // A parsed element keeps its text, so its strings are checked the same way, only without positions.
    private static ParsedSource ParseElement(
        OptionsSource source,
        List<(int Source, OptionsError Error)> errors,
        int index)
    {
        if (TextChecks.FindUnpairedSurrogates(JsonMarshal.GetRawUtf8Value(source.Element)) is { } unpaired)
        {
            AddUnpairedSurrogates(unpaired, utf8: null, source.Origin, errors, index);
            return default;
        }

        return new(null, source.Element, null);
    }

    private static void AddUnpairedSurrogates(
        List<(int Offset, OptionsPath Path)> unpaired,
        ReadOnlySpan<byte> utf8,
        string origin,
        List<(int Source, OptionsError Error)> errors,
        int index)
    {
        LineCounter counter = new(utf8);

        foreach (var (offset, path) in unpaired)
        {
            var error = OptionsError.Syntax(path.ToString(), SR.UnpairedSurrogate);

            if (utf8.IsEmpty)
            {
                errors.Add((index, error.At(origin, null, null)));
            }
            else
            {
                var (line, column) = counter.MoveTo(offset);
                errors.Add((index, error.At(origin, line, column)));
            }
        }
    }

    // Only catches what a converter or a callback does differently the second time, because the check found the rest.
    private static Result<T> Bind<T>(
        RootContract contract,
        byte[] normalized,
        OptionsSource[] sources)
    {
        try
        {
            return JsonSerializer.Deserialize(normalized, (JsonTypeInfo<T>)contract.TypeInfo!)!;
        }
        catch (JsonException exception)
        {
            return OptionsErrors.Create([BindError(exception, ErrorPlacer.JoinOrigins(sources))]);
        }
    }

    // Binds each type from the root keys it declares. The attributes on the class of each type and
    // IValidatableObject.Validate run after the bind without a position, because the pass can't bind the root of
    // several types. A type that fails to bind ends the read with the errors of the types before it.
    private static Result<IReadOnlyList<object>> BindParts(
        RootContract contract,
        byte[] normalized,
        OptionsSource[] sources,
        OptionsReaderSettings settings)
    {
        using var document = JsonDocument.Parse(normalized, settings.DocumentOptions);
        var values = new object[contract.Parts.Count];
        string? origin = null;
        List<OptionsError>? errors = null;

        for (int i = 0; i < values.Length; i++)
        {
            var part = contract.Parts[i];
            var section = (ObjectContract)part.Root;
            using MemoryStream buffer = new();

            using (Utf8JsonWriter writer = new(buffer))
            {
                writer.WriteStartObject();

                foreach (var property in document.RootElement.EnumerateObject())
                {
                    if (section.TryGetMember(property.Name, out _))
                    {
                        property.WriteTo(writer);
                    }
                }

                writer.WriteEndObject();
            }

            try
            {
                values[i] = JsonSerializer.Deserialize(buffer.GetBuffer().AsSpan(0, (int)buffer.Length), part.TypeInfo!)!;
            }
            catch (JsonException exception)
            {
                errors ??= [];
                errors.Add(BindError(exception, origin ??= ErrorPlacer.JoinOrigins(sources)));

                return OptionsErrors.Create(errors);
            }

            if (section.IsValidated)
            {
                foreach (var result in section.Validate(values[i], OptionsError.Subject("")))
                {
                    string path = section.FindMember(result)?.Key ?? "";
                    errors ??= [];
                    errors.Add(OptionsError.InvalidValue(path, result.ErrorMessage).At(origin ??= ErrorPlacer.JoinOrigins(sources), null, null));
                }
            }
        }

        return errors is null ? values : OptionsErrors.Create(errors);
    }

    private static OptionsError BindError(
        JsonException exception,
        string origin)
    {
        return StjErrors.ToError(exception, OptionsPath.Document).At(origin, null, null);
    }
}
