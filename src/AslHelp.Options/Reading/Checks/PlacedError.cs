using AslHelp.Options.Errors;

namespace AslHelp.Options.Reading.Checks;

/// <summary>
///     An error with the source and the token it points at.
/// </summary>
/// <remarks>
///     <see cref="IsAbsence"/> marks an error about a member that isn't set in any source, so the error doesn't point at
///     a single source.
/// </remarks>
internal readonly record struct PlacedError(
    OptionsError Error,
    int Source,
    SourcePlace Place,
    PlaceToken Token,
    bool IsAbsence);
