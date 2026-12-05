using AslHelp.Options.Contracts;
using AslHelp.Options.Errors;
using AslHelp.Options.Reading;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

namespace AslHelp.Options;

/// <summary>
///     Provides methods that read options documents into an options type, with every problem of the documents
///     returned as a value.
/// </summary>
/// <remarks>
///     <para>
///         Under <see cref="OptionsReaderSettings.Default"/>, a document is JSON with comments and trailing commas. Keys
///         match exactly. A key is the member in camel case or the key that
///         <see cref="System.Text.Json.Serialization.JsonPropertyNameAttribute"/> sets. A key that isn't an option
///         fails at every depth. Other settings change these rules as
///         <see cref="OptionsReaderSettings(JsonSerializerOptions)"/> describes. A key such as
///         <c>"output:kind"</c> sets <c>kind</c> in the section <c>output</c>.
///     </para>
///     <para>
///         The read checks every source before it binds, so a failed read returns every problem at once in an
///         <see cref="OptionsErrors"/>, each with its path, origin, line and column. Exceptions are only thrown for
///         invalid arguments and for an options type whose declarations are invalid, never for the content of a
///         source. An exception that code of the options type throws during the read, such as a setter, a converter or
///         a validation attribute, isn't caught.
///     </para>
/// </remarks>
public static class OptionsReader
{
    /// <summary>
    ///     Reads a JSONC document into an options type.
    /// </summary>
    /// <typeparam name="T">The options type.</typeparam>
    /// <param name="json">The text of the document.</param>
    /// <param name="origin">The name of the document in errors, such as its file name.</param>
    /// <returns>
    ///     The bound value or an <see cref="OptionsErrors"/> with every problem of the document.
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
    /// <param name="json">The text of the document.</param>
    /// <param name="origin">The name of the document in errors, such as its file name.</param>
    /// <param name="settings">The settings of the read.</param>
    /// <returns>
    ///     The bound value or an <see cref="OptionsErrors"/> with every problem of the document.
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
    /// <param name="utf8Json">The UTF-8 bytes of the document, with or without a byte order mark.</param>
    /// <param name="origin">The name of the document in errors, such as its file name.</param>
    /// <returns>
    ///     The bound value or an <see cref="OptionsErrors"/> with every problem of the document.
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
    /// <param name="utf8Json">The UTF-8 bytes of the document, with or without a byte order mark.</param>
    /// <param name="origin">The name of the document in errors, such as its file name.</param>
    /// <param name="settings">The settings of the read.</param>
    /// <returns>
    ///     The bound value or an <see cref="OptionsErrors"/> with every problem of the document.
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
    /// <param name="document">The document, as parsed by the caller.</param>
    /// <param name="origin">The name of the document in errors.</param>
    /// <returns>
    ///     The bound value or an <see cref="OptionsErrors"/> with every problem of the document. The errors don't have a
    ///     line and column, since the element doesn't have its text.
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
    /// <param name="document">The document, as parsed by the caller.</param>
    /// <param name="origin">The name of the document in errors.</param>
    /// <param name="settings">The settings of the read.</param>
    /// <returns>
    ///     The bound value or an <see cref="OptionsErrors"/> with every problem of the document. The errors don't have a
    ///     line and column, since the element doesn't have its text.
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
    ///     Reads layered sources into an options type: a base, and overrides that each override the sources before
    ///     them.
    /// </summary>
    /// <typeparam name="T">The options type.</typeparam>
    /// <param name="source">The base source.</param>
    /// <param name="overrides">The sources that override the base, from the first to the last.</param>
    /// <returns>
    ///     The bound value or an <see cref="OptionsErrors"/> with every problem of every source, in source order and
    ///     each source in document order.
    /// </returns>
    /// <exception cref="ArgumentException">
    ///     <paramref name="overrides"/> has a <see langword="null"/> or an object source has an instance of another
    ///     type than <typeparamref name="T"/>.
    /// </exception>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="source"/> or <paramref name="overrides"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     <typeparamref name="T"/> or a type it reaches has an invalid declaration or an object source reads a member
    ///     that can't be <see langword="null"/>.
    /// </exception>
    /// <remarks>
    ///     A section merges member by member and a dictionary entry by entry, while every other value is replaced
    ///     whole, also by a <see langword="null"/>. Required members and the rules between members are judged on the
    ///     merged result. The reader doesn't check a value that a later source replaces.
    /// </remarks>
    public static Result<T> Read<T>(
        OptionsSource source,
        params OptionsSource[] overrides)
    {
        return Read<T>(OptionsReaderSettings.Default, source, overrides);
    }

    /// <summary>
    ///     Reads a base source and overrides into an options type with the given settings, where each override
    ///     overrides the sources before it.
    /// </summary>
    /// <typeparam name="T">The options type.</typeparam>
    /// <param name="settings">The settings of the read.</param>
    /// <param name="source">The base source.</param>
    /// <param name="overrides">The sources that override the base, from the first to the last.</param>
    /// <returns>
    ///     The bound value or an <see cref="OptionsErrors"/> with every problem of every source, in source order and
    ///     each source in document order.
    /// </returns>
    /// <exception cref="ArgumentException">
    ///     <paramref name="overrides"/> has a <see langword="null"/> or an object source has an instance of another
    ///     type than <typeparamref name="T"/>.
    /// </exception>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="settings"/>, <paramref name="source"/> or <paramref name="overrides"/> is
    ///     <see langword="null"/>.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     <typeparamref name="T"/> or a type it reaches has an invalid declaration or an object source reads a member
    ///     that can't be <see langword="null"/>.
    /// </exception>
    /// <remarks>
    ///     A section merges member by member and a dictionary entry by entry, while every other value is replaced
    ///     whole, also by a <see langword="null"/>. Required members and the rules between members are judged on the
    ///     merged result. The reader doesn't check a value that a later source replaces.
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
    ///     value and places each error of the check at the value of its path.
    /// </summary>
    /// <typeparam name="T">The options type.</typeparam>
    /// <param name="settings">The settings of the read.</param>
    /// <param name="check">
    ///     The check of the bound value. It returns an error for each problem, such as one from
    ///     <see cref="OptionsError.Create(string, string)"/>, or nothing when the value is valid.
    /// </param>
    /// <param name="source">The base source.</param>
    /// <param name="overrides">The sources that override the base, from the first to the last.</param>
    /// <returns>
    ///     The bound value, an <see cref="OptionsErrors"/> with every problem of every source, or an
    ///     <see cref="OptionsErrors"/> with the errors of the check in the order the check returns them.
    /// </returns>
    /// <exception cref="ArgumentException">
    ///     <paramref name="overrides"/> has a <see langword="null"/> or an object source has an instance of another
    ///     type than <typeparamref name="T"/>.
    /// </exception>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="settings"/>, <paramref name="check"/>, <paramref name="source"/> or
    ///     <paramref name="overrides"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     <typeparamref name="T"/> or a type it reaches has an invalid declaration or an object source reads a member
    ///     that can't be <see langword="null"/>.
    /// </exception>
    /// <remarks>
    ///     <para>
    ///         The check only runs when the sources read without a problem. An error of the check gets the origin of the
    ///         source that sets the value of its <see cref="OptionsError.Path"/> last, and the line and column of that
    ///         value when the source is JSON text or bytes. A path is written as <see cref="OptionsError.Path"/> writes
    ///         it, with the keys of the settings, such as <c>targets[0].size</c>.
    ///     </para>
    ///     <para>
    ///         An error whose path no source sets is placed like a missing option. It points at the nearest object around
    ///         its path when there's 1 source. It gets the origins of every source when there are several. An error that
    ///         already has an origin or a line keeps its own place.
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

        return OptionsErrors.Create(PlaceChecked(checkErrors, places, sources, settings));
    }

    /// <summary>
    ///     Reads layered sources into several options types that share the root object, each taking the root keys it
    ///     declares.
    /// </summary>
    /// <param name="types">
    ///     The options types. Each has to be an object without a <c>[JsonExtensionData]</c> member. 2 types can't
    ///     declare the same root key.
    /// </param>
    /// <param name="source">The base source.</param>
    /// <param name="overrides">The sources that override the base, from the first to the last.</param>
    /// <returns>
    ///     A value of each type in the order of <paramref name="types"/> or an <see cref="OptionsErrors"/> with every
    ///     problem of every source. A root key that none of the types declares is an error that lists the keys of
    ///     every type, unless every type drops unknown keys.
    /// </returns>
    /// <exception cref="ArgumentException">
    ///     <paramref name="types"/> is empty or has a <see langword="null"/>, <paramref name="overrides"/> has a
    ///     <see langword="null"/>, or an object source has an instance of a type the read doesn't bind.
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
    ///     Reads layered sources into several options types that share the root object with the given settings, each
    ///     taking the root keys it declares.
    /// </summary>
    /// <param name="settings">The settings of the read.</param>
    /// <param name="types">
    ///     The options types. Each has to be an object without a <c>[JsonExtensionData]</c> member. 2 types can't
    ///     declare the same root key.
    /// </param>
    /// <param name="source">The base source.</param>
    /// <param name="overrides">The sources that override the base, from the first to the last.</param>
    /// <returns>
    ///     A value of each type in the order of <paramref name="types"/> or an <see cref="OptionsErrors"/> with every
    ///     problem of every source. A root key that none of the types declares is an error that lists the keys of
    ///     every type, unless every type drops unknown keys.
    /// </returns>
    /// <exception cref="ArgumentException">
    ///     <paramref name="types"/> is empty or has a <see langword="null"/>, <paramref name="overrides"/> has a
    ///     <see langword="null"/>, or an object source has an instance of a type the read doesn't bind.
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

            using (Utf8JsonWriter writer = new(normalized, new JsonWriterOptions { SkipValidation = true }))
            {
                checker = new(writer, settings, sources.Length, textSources) { Places = places };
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

            errors = Place(checker.Errors, sourceErrors, sources, parsed, settings);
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
            errors.Add((index, OptionsError.Syntax("", StjMessages.WithoutPosition(exception.Message)).At(source.Origin, line, column)));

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

    // Gives each error its origin and position. The errors come in source order, each source in document order, and
    // the errors about members that no source sets come last.
    private static List<OptionsError> Place(
        IReadOnlyList<PlacedError> errors,
        List<(int Source, OptionsError Error)> sourceErrors,
        OptionsSource[] sources,
        ParsedSource[] parsed,
        OptionsReaderSettings settings)
    {
        var positions = new Dictionary<(SourcePlace, PlaceToken), (int Line, int Column)>[sources.Length];
        string allOrigins = JoinOrigins(sources);

        for (int i = 0; i < sources.Length; i++)
        {
            int source = i;
            var wanted = errors.Where(error => error.Source == source && !error.IsAbsence).Select(static error => (error.Place, error.Token));

            positions[i] = parsed[i].Utf8 is { } utf8 ? SourcePositions.Find(utf8, [.. wanted], settings.ReaderOptions) : [];
        }

        OptionsError placeOne(PlacedError error)
        {
            if (error.IsAbsence)
            {
                return error.Error.At(allOrigins, null, null);
            }

            string origin = sources[error.Source].Origin;

            return positions[error.Source].TryGetValue((error.Place, error.Token), out var position)
                ? error.Error.At(origin, position.Line, position.Column)
                : error.Error.At(origin, null, null);
        }

        // The pass reports the values of a member together, such as the colon keys of a section or the items of a list
        // before the count of the list, so the errors of the pass are sorted by where they are in their source. The
        // errors a source has before the pass, such as a syntax error, come first.
        var fromSources = sourceErrors.Select(static pair => (Order: pair.Source, Place: (int[])[], pair.Error));
        var fromCheck = errors.Select(error => error.IsAbsence
            ? (Order: sources.Length, Place: [], Error: placeOne(error))
            : (Order: error.Source, Place: error.Place.DocumentOrder(error.Token), Error: placeOne(error)));

        return
        [
            .. fromSources.Concat(fromCheck)
                .OrderBy(static entry => entry.Order)
                .ThenBy(static entry => entry.Place, DocumentOrderComparer.Instance)
                .Select(static entry => entry.Error),
        ];
    }

    // Sets the origin and position of each check error without an origin or a line to those of the value at its path.
    private static OptionsError[] PlaceChecked(
        List<OptionsError> errors,
        Dictionary<string, Anchor> places,
        OptionsSource[] sources,
        OptionsReaderSettings settings)
    {
        var anchors = errors
            .Select(error => error.Origin.Length == 0 && error.Line is null ? FindAnchor(error.Path, places, sources.Length) : null)
            .ToArray();
        var positions = new Dictionary<(SourcePlace, PlaceToken), (int Line, int Column)>[sources.Length];

        for (int i = 0; i < sources.Length; i++)
        {
            int source = i;
            var wanted = anchors.OfType<Anchor>().Where(anchor => anchor.Source == source).Select(static anchor => (anchor.Place, anchor.Token));

            positions[i] = sources[i].Utf8 is { } utf8 ? SourcePositions.Find(utf8, [.. wanted], settings.ReaderOptions) : [];
        }

        var placed = new OptionsError[errors.Count];
        string? allOrigins = null;

        for (int i = 0; i < placed.Length; i++)
        {
            var error = errors[i];

            if (error.Origin.Length > 0 || error.Line is not null)
            {
                placed[i] = error;
            }
            else if (anchors[i] is not { } anchor)
            {
                placed[i] = error.At(allOrigins ??= JoinOrigins(sources), null, null);
            }
            else
            {
                string origin = sources[anchor.Source].Origin;

                placed[i] = positions[anchor.Source].TryGetValue((anchor.Place, anchor.Token), out var position)
                    ? error.At(origin, position.Line, position.Column)
                    : error.At(origin, null, null);
            }
        }

        return placed;
    }

    // Returns the place of the value at a path. A path that no source sets is placed like a missing option. It gets the
    // place of the nearest object around it when there's 1 source and null for every source otherwise.
    private static Anchor? FindAnchor(
        string path,
        Dictionary<string, Anchor> places,
        int sourceCount)
    {
        if (places.TryGetValue(path, out var anchor))
        {
            return anchor;
        }

        if (sourceCount > 1)
        {
            return null;
        }

        // Cuts the path before each dot or bracket from the end. A cut inside a quoted key doesn't match any path the pass
        // writes, because its quote isn't closed.
        for (int i = path.Length - 1; i > 0; i--)
        {
            if ((path[i] is '.' or '[') && places.TryGetValue(path[..i], out anchor))
            {
                return anchor;
            }
        }

        return places.TryGetValue("", out anchor) ? anchor : null;
    }

    // Nothing is left for STJ to refuse, except what a converter or a callback decides differently the second time.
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
            return OptionsErrors.Create([BindError(exception, JoinOrigins(sources))]);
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
                errors.Add(BindError(exception, origin ??= JoinOrigins(sources)));

                return OptionsErrors.Create(errors);
            }

            if (section.IsValidated)
            {
                foreach (var result in section.Validate(values[i], OptionsError.Subject("")))
                {
                    string path = section.FindMember(result)?.Key ?? "";
                    errors ??= [];
                    errors.Add(OptionsError.InvalidValue(path, result.ErrorMessage).At(origin ??= JoinOrigins(sources), null, null));
                }
            }
        }

        return errors is null ? values : OptionsErrors.Create(errors);
    }

    private static OptionsError BindError(
        JsonException exception,
        string origin)
    {
        string message = exception.Message;
        var error = OptionsError.InvalidValue(StjPath.Translate(exception.Path), StjMessages.IsStjText(message) ? null : message);

        return error.At(origin, null, null);
    }

    // Returns the origins of every source, for an error that belongs to all of them.
    private static string JoinOrigins(OptionsSource[] sources)
    {
        return string.Join(", ", sources.Select(static source => source.Origin));
    }
}

/// <summary>
///     Compares the numbers of <see cref="SourcePlace.DocumentOrder"/> one by one, where a shorter list that starts
///     the other comes first.
/// </summary>
file sealed class DocumentOrderComparer : IComparer<int[]>
{
    public static readonly DocumentOrderComparer Instance = new();

    public int Compare(
        int[]? x,
        int[]? y)
    {
        int length = Math.Min(x!.Length, y!.Length);

        for (int i = 0; i < length; i++)
        {
            if (x[i] != y[i])
            {
                return x[i].CompareTo(y[i]);
            }
        }

        return x.Length.CompareTo(y.Length);
    }
}

/// <summary>
///     A source parsed for the check: its document or the caller's element, and its bytes when it has positions.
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
