namespace AslHelp.Options.Errors;

/// <summary>
///     Specifies the kind of problem an <see cref="OptionsError"/> describes.
/// </summary>
public enum OptionsErrorKind
{
    /// <summary>
    ///     The text isn't valid JSON or valid UTF-8, contains half of a surrogate pair, or contains data after the value.
    /// </summary>
    Syntax,

    /// <summary>
    ///     A value nests deeper than <see cref="System.Text.Json.JsonSerializerOptions.MaxDepth"/> allows, which is 64
    ///     levels by default.
    /// </summary>
    TooDeep,

    /// <summary>
    ///     An object sets a key twice and the settings don't allow repeated keys. Another spelling or a colon key of the
    ///     same member counts as the same key.
    /// </summary>
    DuplicateKey,

    /// <summary>
    ///     A key isn't an option of its object.
    /// </summary>
    UnknownKey,

    /// <summary>
    ///     A colon key has an empty name, reaches into a value that isn't a section, or reaches the same section type
    ///     twice.
    /// </summary>
    InvalidColonKey,

    /// <summary>
    ///     A section is spelled out and also set through a colon key in the same source.
    /// </summary>
    ColonKeyConflict,

    /// <summary>
    ///     A required option is missing or empty.
    /// </summary>
    MissingRequired,

    /// <summary>
    ///     An option is <see langword="null"/> but doesn't take <see langword="null"/>.
    /// </summary>
    NullNotAllowed,

    /// <summary>
    ///     A value has the wrong JSON kind, such as a string for a number.
    /// </summary>
    TypeMismatch,

    /// <summary>
    ///     A number isn't whole, or a text isn't a valid number or <c>"0x"</c> hex string.
    /// </summary>
    InvalidNumber,

    /// <summary>
    ///     A number is outside the range of its type or its <c>[Range]</c>.
    /// </summary>
    OutOfRange,

    /// <summary>
    ///     A text isn't a name or an alias of the enum.
    /// </summary>
    UnknownChoice,

    /// <summary>
    ///     A string, a list or a dictionary has too few or too many characters, items or entries.
    /// </summary>
    InvalidLength,

    /// <summary>
    ///     A string doesn't match the pattern of its <c>[RegularExpression]</c>.
    /// </summary>
    PatternMismatch,

    /// <summary>
    ///     Matching a string against its pattern took longer than the time limit.
    /// </summary>
    PatternTimeout,

    /// <summary>
    ///     System.Text.Json, a converter, a validation attribute,
    ///     <see cref="System.ComponentModel.DataAnnotations.IValidatableObject.Validate"/> or a check passed to
    ///     <see cref="OptionsReader"/> found the value invalid.
    /// </summary>
    InvalidValue,
}
