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
///     Some documents are valid in the schema but fail to read, for reasons such as:
///     <list type="bullet">
///         <item>
///             <description>
///                 a string that doesn't stand for a value of its enum
///             </description>
///         </item>
///         <item>
///             <description>
///                 a repeated key when the settings don't allow it
///             </description>
///         </item>
///         <item>
///             <description>
///                 a value that nests deeper than <see cref="System.Text.Json.JsonSerializerOptions.MaxDepth"/>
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
///                 a value that only has the right form, such as the time span <c>25:00:00</c>
///             </description>
///         </item>
///         <item>
///             <description>
///                 a value that fails in a converter, another validation attribute or
///                 <see cref="System.ComponentModel.DataAnnotations.IValidatableObject.Validate"/>
///             </description>
///         </item>
///         <item>
///             <description>
///                 a missing <see cref="RequiredWhenAttribute"/> option when its enum sibling is written in another
///                 form, such as <c>File</c> for <c>file</c>
///             </description>
///         </item>
///     </list>
/// </remarks>
public static class OptionsSchemaExporter
{
    /// <summary>
    ///     Exports the schema for an options type.
    /// </summary>
    /// <typeparam name="T">The options type.</typeparam>
    /// <param name="title">The title of the schema.</param>
    /// <returns>
    ///     A new draft 2020-12 schema.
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
    ///     Exports the schema for an options type with the specified settings.
    /// </summary>
    /// <typeparam name="T">The options type.</typeparam>
    /// <param name="title">The title of the schema.</param>
    /// <param name="settings">The settings that the documents are read with.</param>
    /// <returns>
    ///     A new draft 2020-12 schema.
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
    ///     Exports the schema for several options types that share the root object.
    /// </summary>
    /// <param name="types">The options types.</param>
    /// <param name="title">The title of the schema.</param>
    /// <returns>
    ///     A new draft 2020-12 schema with the options of every type.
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
    ///     Exports the schema for several options types that share the root object, with the specified settings.
    /// </summary>
    /// <param name="types">The options types.</param>
    /// <param name="title">The title of the schema.</param>
    /// <param name="settings">The settings that the documents are read with.</param>
    /// <returns>
    ///     A new draft 2020-12 schema with the options of every type.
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
