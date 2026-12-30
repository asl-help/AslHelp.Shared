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
///     Provides methods that read 1 or more sources into options types and return every problem they find.
/// </summary>
/// <remarks>
///     In a read of several sources, sections and dictionaries are merged. Any other value is replaced, even by
///     <see langword="null"/>.
///     A value that a later source replaces isn't checked against the type and the rules of its option.
///     The methods don't throw for the content of a document or a text source.
///     A <see cref="JsonException"/> from a converter or a setter is returned as a problem.
///     Any other exception from a setter, a converter, a validation attribute or
///     <see cref="System.ComponentModel.DataAnnotations.IValidatableObject.Validate"/> isn't caught.
/// </remarks>
public static class OptionsReader
{
    /// <summary>
    ///     Reads a JSONC document into an options type.
    /// </summary>
    /// <typeparam name="T">The options type.</typeparam>
    /// <param name="json">The text of the document.</param>
    /// <param name="origin">The name of the document, such as its file name.</param>
    /// <returns>
    ///     The bound value if the read succeeds, or an <see cref="OptionsErrors"/> for a failure.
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
    ///     Reads a JSONC document into an options type with the specified settings.
    /// </summary>
    /// <typeparam name="T">The options type.</typeparam>
    /// <param name="json">The text of the document.</param>
    /// <param name="origin">The name of the document, such as its file name.</param>
    /// <param name="settings">The settings to read with.</param>
    /// <returns>
    ///     The bound value if the read succeeds, or an <see cref="OptionsErrors"/> for a failure.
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
    ///     Reads the UTF-8 bytes of a JSONC document into an options type.
    /// </summary>
    /// <typeparam name="T">The options type.</typeparam>
    /// <param name="utf8Json">The UTF-8 bytes of the document, with or without a byte order mark.</param>
    /// <param name="origin">The name of the document, such as its file name.</param>
    /// <returns>
    ///     The bound value if the read succeeds, or an <see cref="OptionsErrors"/> for a failure.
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
    ///     Reads the UTF-8 bytes of a JSONC document into an options type with the specified settings.
    /// </summary>
    /// <typeparam name="T">The options type.</typeparam>
    /// <param name="utf8Json">The UTF-8 bytes of the document, with or without a byte order mark.</param>
    /// <param name="origin">The name of the document, such as its file name.</param>
    /// <param name="settings">The settings to read with.</param>
    /// <returns>
    ///     The bound value if the read succeeds, or an <see cref="OptionsErrors"/> for a failure.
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
    /// <param name="origin">The name of the document, such as its file name.</param>
    /// <returns>
    ///     The bound value if the read succeeds, or an <see cref="OptionsErrors"/> for a failure.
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
    /// <remarks>
    ///     The problems don't have a line or a column.
    /// </remarks>
    public static Result<T> Read<T>(
        JsonElement document,
        string origin)
    {
        return Read<T>(document, origin, OptionsReaderSettings.Default);
    }

    /// <summary>
    ///     Reads a parsed document into an options type with the specified settings.
    /// </summary>
    /// <typeparam name="T">The options type.</typeparam>
    /// <param name="document">The parsed document.</param>
    /// <param name="origin">The name of the document, such as its file name.</param>
    /// <param name="settings">The settings to read with.</param>
    /// <returns>
    ///     The bound value if the read succeeds, or an <see cref="OptionsErrors"/> for a failure.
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
    /// <remarks>
    ///     The problems don't have a line or a column.
    /// </remarks>
    public static Result<T> Read<T>(
        JsonElement document,
        string origin,
        OptionsReaderSettings settings)
    {
        return Read<T>(settings, OptionsSource.Json(document, origin));
    }

    /// <summary>
    ///     Reads 1 or more sources into an options type.
    /// </summary>
    /// <typeparam name="T">The options type.</typeparam>
    /// <param name="source">The first source.</param>
    /// <param name="overrides">The other sources. Each one overrides the sources before it.</param>
    /// <returns>
    ///     The bound value if the read succeeds, or an <see cref="OptionsErrors"/> for a failure.
    /// </returns>
    /// <exception cref="ArgumentException">
    ///     <paramref name="overrides"/> contains <see langword="null"/>, or an object source has an instance of a type
    ///     other than <typeparamref name="T"/>.
    /// </exception>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="source"/> or <paramref name="overrides"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     <typeparamref name="T"/> or a type it reaches has an invalid declaration, or an object source has a member
    ///     that <see cref="OptionsSource.Object(object, string)"/> doesn't support.
    /// </exception>
    public static Result<T> Read<T>(
        OptionsSource source,
        params OptionsSource[] overrides)
    {
        return Read<T>(OptionsReaderSettings.Default, source, overrides);
    }

    /// <summary>
    ///     Reads 1 or more sources into an options type with the specified settings.
    /// </summary>
    /// <typeparam name="T">The options type.</typeparam>
    /// <param name="settings">The settings to read with.</param>
    /// <param name="source">The first source.</param>
    /// <param name="overrides">The other sources. Each one overrides the sources before it.</param>
    /// <returns>
    ///     The bound value if the read succeeds, or an <see cref="OptionsErrors"/> for a failure.
    /// </returns>
    /// <exception cref="ArgumentException">
    ///     <paramref name="overrides"/> contains <see langword="null"/>, or an object source has an instance of a type
    ///     other than <typeparamref name="T"/>.
    /// </exception>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="settings"/>, <paramref name="source"/> or <paramref name="overrides"/> is
    ///     <see langword="null"/>.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     <typeparamref name="T"/> or a type it reaches has an invalid declaration, or an object source has a member
    ///     that <see cref="OptionsSource.Object(object, string)"/> doesn't support.
    /// </exception>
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
    ///     Reads 1 or more sources into an options type with the specified settings and runs a check on the bound
    ///     value.
    /// </summary>
    /// <typeparam name="T">The options type.</typeparam>
    /// <param name="settings">The settings to read with.</param>
    /// <param name="check">
    ///     The check to run on the bound value. It returns an error for each problem, or an empty sequence for a valid
    ///     value.
    /// </param>
    /// <param name="source">The first source.</param>
    /// <param name="overrides">The other sources. Each one overrides the sources before it.</param>
    /// <returns>
    ///     The bound value if the read and the check succeed, or an <see cref="OptionsErrors"/> for a failure.
    /// </returns>
    /// <exception cref="ArgumentException">
    ///     <paramref name="overrides"/> contains <see langword="null"/>, or an object source has an instance of a type
    ///     other than <typeparamref name="T"/>.
    /// </exception>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="settings"/>, <paramref name="check"/>, <paramref name="source"/> or
    ///     <paramref name="overrides"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     <typeparamref name="T"/> or a type it reaches has an invalid declaration, or an object source has a member
    ///     that <see cref="OptionsSource.Object(object, string)"/> doesn't support.
    /// </exception>
    /// <remarks>
    ///     The check only runs when the read succeeds.
    ///     Create its errors with <see cref="OptionsError.Create(string, string)"/>. Write the keys in a path as a
    ///     document does.
    ///     An error without an origin and a line gets the place of the value at its path, or the place of a missing
    ///     option when no source sets the path.
    ///     An error that already has an origin or a line isn't changed.
    ///     When the check returns an error, the converters, the validation attributes and
    ///     <see cref="System.ComponentModel.DataAnnotations.IValidatableObject.Validate"/> of the options type run once
    ///     more.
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

        // Checks the sources again, because only a failed check needs the place of each path.
        Dictionary<string, Anchor> places = [];
        _ = Check(contract, sources, settings, places, out _);

        return OptionsErrors.Create(ErrorPlacer.PlaceChecked(checkErrors, places, sources, settings));
    }

    /// <summary>
    ///     Reads 1 or more sources into several options types that share the root object.
    /// </summary>
    /// <param name="types">
    ///     The options types. Each has to be an object without a <c>[JsonExtensionData]</c> member. 2 types can't have
    ///     the same root key.
    /// </param>
    /// <param name="source">The first source.</param>
    /// <param name="overrides">The other sources. Each one overrides the sources before it.</param>
    /// <returns>
    ///     A value for each type in the order of <paramref name="types"/> if the read succeeds, or an
    ///     <see cref="OptionsErrors"/> for a failure.
    /// </returns>
    /// <exception cref="ArgumentException">
    ///     <paramref name="types"/> is empty or contains <see langword="null"/>, <paramref name="overrides"/> contains
    ///     <see langword="null"/>, or an object source has an instance of a type that isn't in
    ///     <paramref name="types"/>.
    /// </exception>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="types"/>, <paramref name="source"/> or <paramref name="overrides"/> is
    ///     <see langword="null"/>.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     A type has an invalid declaration, the types can't share the root object, or an object source has a member
    ///     that <see cref="OptionsSource.Object(object, string)"/> doesn't support.
    /// </exception>
    /// <remarks>
    ///     A root key that isn't in any of the types is an error, unless it's <c>$schema</c> or every type skips
    ///     unknown keys.
    /// </remarks>
    public static Result<IReadOnlyList<object>> Read(
        IReadOnlyList<Type> types,
        OptionsSource source,
        params OptionsSource[] overrides)
    {
        return Read(OptionsReaderSettings.Default, types, source, overrides);
    }

    /// <summary>
    ///     Reads 1 or more sources into several options types that share the root object, with the specified settings.
    /// </summary>
    /// <param name="settings">The settings to read with.</param>
    /// <param name="types">
    ///     The options types. Each has to be an object without a <c>[JsonExtensionData]</c> member. 2 types can't have
    ///     the same root key.
    /// </param>
    /// <param name="source">The first source.</param>
    /// <param name="overrides">The other sources. Each one overrides the sources before it.</param>
    /// <returns>
    ///     A value for each type in the order of <paramref name="types"/> if the read succeeds, or an
    ///     <see cref="OptionsErrors"/> for a failure.
    /// </returns>
    /// <exception cref="ArgumentException">
    ///     <paramref name="types"/> is empty or contains <see langword="null"/>, <paramref name="overrides"/> contains
    ///     <see langword="null"/>, or an object source has an instance of a type that isn't in
    ///     <paramref name="types"/>.
    /// </exception>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="settings"/>, <paramref name="types"/>, <paramref name="source"/> or
    ///     <paramref name="overrides"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     A type has an invalid declaration, the types can't share the root object, or an object source has a member
    ///     that <see cref="OptionsSource.Object(object, string)"/> doesn't support.
    /// </exception>
    /// <remarks>
    ///     A root key that isn't in any of the types is an error, unless it's <c>$schema</c> or every type skips
    ///     unknown keys.
    /// </remarks>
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

    // Returns the checked document, or `null` with the errors. Fills `places` when it isn't `null`.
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

    // Checks the strings, because the text of a parsed element can still contain an escaped unpaired surrogate.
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

    // Catches errors from a converter or a callback, because the check already found every other problem.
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

            // Validates each type here, because the check can't bind the root of several types.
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
