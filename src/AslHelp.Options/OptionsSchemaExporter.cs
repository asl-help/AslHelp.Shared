using AslHelp.Options.Contracts;
using AslHelp.Options.Schema;
using System;
using System.Collections.Generic;
using System.Text.Json.Nodes;

namespace AslHelp.Options;

/// <summary>
///     Provides a method that exports the JSON schema of the documents <see cref="OptionsReader"/> reads.
/// </summary>
/// <remarks>
///     <para>
///         The schema is generated from the same contract the reader checks a document against, so every document the
///         reader takes validates against the schema. It states the colon keys of every object, an enum name in any
///         ASCII letter case, both spellings of an integer, the rules of the validation attributes,
///         <see cref="RequiredWhenAttribute"/> and <see cref="RequiredAnyOfAttribute"/>.
///     </para>
///     <para>
///         The schema follows the settings of the read. It takes keys in any letter case when
///         <see cref="System.Text.Json.JsonSerializerOptions.PropertyNameCaseInsensitive"/> is on. It takes unknown keys
///         where the reader drops them. The depth, comments and trailing commas of the settings aren't part of a schema.
///     </para>
///     <para>
///         The schema takes a few documents the reader refuses, because JSON Schema can't state their rules: a key that
///         is set twice when the settings refuse repeated keys, a document that nests deeper than
///         <see cref="System.Text.Json.JsonSerializerOptions.MaxDepth"/> levels, a hex string past the range of its type
///         or its <see cref="System.ComponentModel.DataAnnotations.RangeAttribute"/>, an integer dictionary key or the
///         number of an enum key past the range of its type, a pointer-sized integer past the range of a 32-bit process,
///         a date, a URI or another value System.Text.Json reads itself that has the right form and still isn't valid,
///         such as the time span <c>25:00:00</c>, a value that fails in a converter, in another validation attribute or in
///         <see cref="System.ComponentModel.DataAnnotations.IValidatableObject.Validate"/>, a regular
///         expression that JavaScript reads differently from .NET, a number that a validator compares with less precision
///         than the reader does, a dictionary key that System.Text.Json fails to read when its type doesn't have a
///         pattern, such as the key <c>x</c> of a <see cref="double"/> dictionary, a key that ends in a line feed,
///         which a validator on .NET regular expressions can match with the pattern of a key, and a number with an
///         exponent that System.Text.Json on .NET Framework fails to read, such as <c>1e-2147483648</c> for a
///         <see cref="double"/>.
///     </para>
///     <para>
///         A <see cref="float"/>, <see cref="double"/> or <see cref="decimal"/> dictionary key such as <c>1e400</c> can
///         read on one framework and fail on another, because the runtime reads its text.
///     </para>
///     <para>
///         JSON Schema doesn't define an object that sets a key twice. The reader takes the last value of such a key. A
///         validator that reads another value of it can disagree with the reader about the document.
///     </para>
///     <para>
///         For a key with a letter outside ASCII, a reader on .NET can disagree with a schema exported on .NET Framework
///         and the other way around, because the 2 frameworks fold some of those letters differently.
///     </para>
/// </remarks>
public static class OptionsSchemaExporter
{
    /// <summary>
    ///     Exports the schema of the documents <see cref="OptionsReader.Read{T}(string, string)"/> reads into an
    ///     options type.
    /// </summary>
    /// <typeparam name="T">The options type.</typeparam>
    /// <param name="title">The title of the schema.</param>
    /// <returns>
    ///     A new draft 2020-12 schema, which opens with the draft and the title. Each nested options type is 1 entry in
    ///     <c>$defs</c>.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="title"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     <typeparamref name="T"/> or a type it reaches has an invalid declaration.
    /// </exception>
    public static JsonObject Export<T>(string title)
    {
        return Export<T>(title, OptionsReaderSettings.Default);
    }

    /// <summary>
    ///     Exports the schema of the documents <see cref="OptionsReader.Read{T}(string, string, OptionsReaderSettings)"/>
    ///     reads into an options type with the same settings.
    /// </summary>
    /// <typeparam name="T">The options type.</typeparam>
    /// <param name="title">The title of the schema.</param>
    /// <param name="settings">The settings of the read the schema describes.</param>
    /// <returns>
    ///     A new draft 2020-12 schema, which opens with the draft and the title. Each nested options type is 1 entry in
    ///     <c>$defs</c>.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="title"/> or <paramref name="settings"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     <typeparamref name="T"/> or a type it reaches has an invalid declaration.
    /// </exception>
    public static JsonObject Export<T>(
        string title,
        OptionsReaderSettings settings)
    {
        ArgumentNullException.ThrowIfNull(title);
        ArgumentNullException.ThrowIfNull(settings);

        return new SchemaBuilder(settings).Build(title, RootContract.Get(typeof(T), settings));
    }

    /// <summary>
    ///     Exports the schema of the documents <see cref="OptionsReader.Read(IReadOnlyList{Type}, OptionsSource, OptionsSource[])"/>
    ///     reads into several options types that share the root object.
    /// </summary>
    /// <param name="types">The options types.</param>
    /// <param name="title">The title of the schema.</param>
    /// <returns>
    ///     A new draft 2020-12 schema, whose root has the members and rules of every type.
    /// </returns>
    /// <exception cref="ArgumentException">
    ///     <paramref name="types"/> is empty or has a <see langword="null"/>.
    /// </exception>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="types"/> or <paramref name="title"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     A type has an invalid declaration or the types can't share the root object.
    /// </exception>
    public static JsonObject Export(
        IReadOnlyList<Type> types,
        string title)
    {
        return Export(types, title, OptionsReaderSettings.Default);
    }

    /// <summary>
    ///     Exports the schema of the documents
    ///     <see cref="OptionsReader.Read(OptionsReaderSettings, IReadOnlyList{Type}, OptionsSource, OptionsSource[])"/> reads
    ///     into several options types that share the root object, with the same settings.
    /// </summary>
    /// <param name="types">The options types.</param>
    /// <param name="title">The title of the schema.</param>
    /// <param name="settings">The settings of the read the schema describes.</param>
    /// <returns>
    ///     A new draft 2020-12 schema, whose root has the members and rules of every type.
    /// </returns>
    /// <exception cref="ArgumentException">
    ///     <paramref name="types"/> is empty or has a <see langword="null"/>.
    /// </exception>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="types"/>, <paramref name="title"/> or <paramref name="settings"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     A type has an invalid declaration or the types can't share the root object.
    /// </exception>
    public static JsonObject Export(
        IReadOnlyList<Type> types,
        string title,
        OptionsReaderSettings settings)
    {
        ArgumentNullException.ThrowIfNull(title);
        ArgumentNullException.ThrowIfNull(settings);

        return new SchemaBuilder(settings).Build(title, RootContract.Get(types, settings));
    }
}
