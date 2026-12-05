namespace AslHelp.Options.Reading.Checks;

/// <summary>
///     The place an error points at. For an object, that's the object's opening token or the colon key that made it.
/// </summary>
internal readonly record struct Anchor(
    int Source,
    SourcePlace Place,
    PlaceToken Token);
