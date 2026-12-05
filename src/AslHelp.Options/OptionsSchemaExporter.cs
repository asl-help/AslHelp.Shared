using AslHelp.Options.Contracts;
using AslHelp.Options.Schema;
using System;
using System.Collections.Generic;
using System.Text.Json.Nodes;

namespace AslHelp.Options;

/// <summary>
///     Provides methods that export the JSON schema for the documents that <see cref="OptionsReader"/> reads.
/// </summary>
/// <remarks>
///     <para>
///         Every document the reader takes validates against the schema, because the schema comes from the same
///         contract that the reader checks a document against. It covers the colon keys of every object, integers as a
///         number or a hex string, the rules of the validation attributes, <see cref="RequiredWhenAttribute"/> and
///         <see cref="RequiredAnyOfAttribute"/>.
///     </para>
///     <para>
///         An enum lists its names and aliases for an editor to complete and takes any string. Only the reader refuses a
///         string that isn't a value of the enum. A <see cref="RequiredWhenAttribute"/> on an enum sibling only matches
///         the names, the aliases and the number of its value.
///     </para>
///     <para>
///         The schema follows the settings. It takes keys in any letter case when
///         <see cref="System.Text.Json.JsonSerializerOptions.PropertyNameCaseInsensitive"/> is on and takes unknown keys
///         where the reader drops them. The depth, comment and trailing comma settings aren't part of a schema.
///     </para>
///     <para>
///         The schema takes some documents that fail to read, because JSON Schema can't express their rules:
///     </para>
///     <list type="bullet">
///         <item>
///             <description>a key that's set twice when the settings don't allow repeated keys</description>
///         </item>
///         <item>
///             <description>
///                 a document that nests deeper than <see cref="System.Text.Json.JsonSerializerOptions.MaxDepth"/>
///             </description>
///         </item>
///         <item>
///             <description>
///                 a hex string outside the range of its type or its
///                 <see cref="System.ComponentModel.DataAnnotations.RangeAttribute"/>
///             </description>
///         </item>
///         <item>
///             <description>
///                 a date, a URI or another value that System.Text.Json reads itself, which has the right form but still
///                 isn't valid, such as the time span <c>25:00:00</c>
///             </description>
///         </item>
///         <item>
///             <description>
///                 a value that fails in a converter, in another validation attribute or in
///                 <see cref="System.ComponentModel.DataAnnotations.IValidatableObject.Validate"/>
///             </description>
///         </item>
///     </list>
/// </remarks>
public static class OptionsSchemaExporter
{
    /// <summary>
    ///     Exports the schema for the documents that <see cref="OptionsReader.Read{T}(string, string)"/> reads into an
    ///     options type.
    /// </summary>
    /// <typeparam name="T">The options type.</typeparam>
    /// <param name="title">The title of the schema.</param>
    /// <returns>
    ///     A new draft 2020-12 schema whose first keys are <c>$schema</c> and <c>title</c>, with 1 <c>$defs</c> entry
    ///     for each nested options type.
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
    ///     Exports the schema for the documents that
    ///     <see cref="OptionsReader.Read{T}(string, string, OptionsReaderSettings)"/> reads into an options type with the
    ///     same settings.
    /// </summary>
    /// <typeparam name="T">The options type.</typeparam>
    /// <param name="title">The title of the schema.</param>
    /// <param name="settings">The settings of the read that the schema describes.</param>
    /// <returns>
    ///     A new draft 2020-12 schema whose first keys are <c>$schema</c> and <c>title</c>, with 1 <c>$defs</c> entry
    ///     for each nested options type.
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
    ///     Exports the schema for the documents that
    ///     <see cref="OptionsReader.Read(IReadOnlyList{Type}, OptionsSource, OptionsSource[])"/> reads into several
    ///     options types that share the root object.
    /// </summary>
    /// <param name="types">The options types.</param>
    /// <param name="title">The title of the schema.</param>
    /// <returns>
    ///     A new draft 2020-12 schema whose root contains the members and rules of every type.
    /// </returns>
    /// <exception cref="ArgumentException">
    ///     <paramref name="types"/> is empty or contains <see langword="null"/>.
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
    ///     Exports the schema for the documents that
    ///     <see cref="OptionsReader.Read(OptionsReaderSettings, IReadOnlyList{Type}, OptionsSource, OptionsSource[])"/> reads
    ///     into several options types that share the root object, with the same settings.
    /// </summary>
    /// <param name="types">The options types.</param>
    /// <param name="title">The title of the schema.</param>
    /// <param name="settings">The settings of the read that the schema describes.</param>
    /// <returns>
    ///     A new draft 2020-12 schema whose root contains the members and rules of every type.
    /// </returns>
    /// <exception cref="ArgumentException">
    ///     <paramref name="types"/> is empty or contains <see langword="null"/>.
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
