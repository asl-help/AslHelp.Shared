namespace AslHelp.Options.Reading.Checks;

/// <summary>
///     The place an error points at, which for an object is its opening token or the colon key that created it.
/// </summary>
internal readonly record struct Anchor(
    int Source,
    SourcePlace Place,
    PlaceToken Token);
