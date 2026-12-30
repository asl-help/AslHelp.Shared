using AslHelp.Options.Errors;

namespace AslHelp.Options.Reading.Checks;

/// <summary>
///     Represents an error with its place, or an error that belongs to every source when <see cref="IsAbsence"/> is
///     set.
/// </summary>
internal readonly record struct PlacedError(
    OptionsError Error,
    int Source,
    SourcePlace Place,
    PlaceToken Token,
    bool IsAbsence);
