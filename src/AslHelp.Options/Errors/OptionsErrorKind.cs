namespace AslHelp.Options.Errors;

/// <summary>
///     Specifies the kind of problem an <see cref="OptionsError"/> describes.
/// </summary>
public enum OptionsErrorKind
{
    /// <summary>
    ///     The text isn't valid JSON, or it has data after the value.
    /// </summary>
    Syntax,

    /// <summary>
    ///     A value nests deeper than 64 levels.
    /// </summary>
    TooDeep,

    /// <summary>
    ///     An object sets a key twice and the settings refuse repeated keys. Another spelling or a colon key of the same
    ///     member counts as the same key.
    /// </summary>
    DuplicateKey,

    /// <summary>
    ///     A key isn't an option of its object.
    /// </summary>
    UnknownKey,

    /// <summary>
    ///     A colon key has an empty name, or it reaches into a value that isn't a section.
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
    ///     A number is past the range of its type or of a <c>[Range]</c>.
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
    ///     A converter, a validation attribute or <see cref="System.ComponentModel.DataAnnotations.IValidatableObject.Validate"/>
    ///     refused the value.
    /// </summary>
    InvalidValue,
}
