using System;
using System.Collections.Generic;
using System.Text.Json;

namespace AslHelp.Options.Reading.Checks;

/// <summary>
///     Represents 1 key of an object, where <see cref="RawKey"/> and <see cref="KeyPath"/> keep the spelling of the
///     source for the errors of colon keys.
/// </summary>
internal readonly record struct Entry(
    string Key,
    string RawKey,
    OptionsPath KeyPath,
    JsonElement Value,
    SourcePlace Place,
    int Source)
{
    /// <summary>
    ///     Gets the types that the colon key has already entered, which it can't enter again.
    /// </summary>
    public HashSet<Type>? ColonEntered { get; init; }

    /// <summary>
    ///     Gets a value indicating whether the entry is the rest of a colon key.
    /// </summary>
    public bool IsColon { get; init; }
}
