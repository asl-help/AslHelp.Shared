using System;
using System.Collections.Generic;
using System.Text.Json;

namespace AslHelp.Options.Reading.Checks;

/// <summary>
///     One key of an object during the pass, with its value and its place in the source.
/// </summary>
/// <param name="Key">The key, or the rest of a colon key after the names the pass has followed already.</param>
/// <param name="RawKey">The key as the source writes it, for the messages of colon keys.</param>
/// <param name="KeyPath">The path of the key as the source writes it, for the errors of colon keys.</param>
/// <param name="Value">The value.</param>
/// <param name="Place">Where the property sits in the source.</param>
/// <param name="Source">The index of the source the key is in.</param>
internal readonly record struct Entry(
    string Key,
    string RawKey,
    OptionsPath KeyPath,
    JsonElement Value,
    SourcePlace Place,
    int Source)
{
    /// <summary>
    ///     The types a colon key has entered on its way to this entry, which it can't enter again.
    /// </summary>
    public HashSet<Type>? ColonEntered { get; init; }

    /// <summary>
    ///     Whether the entry is the rest of a colon key, which sets a member of the section instead of the section itself.
    /// </summary>
    public bool IsColon { get; init; }
}
