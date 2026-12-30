namespace AslHelp.Options.Reading.Checks;

/// <summary>
///     Represents the place in a source that an error points at.
/// </summary>
internal readonly record struct Anchor(
    int Source,
    SourcePlace Place,
    PlaceToken Token);
