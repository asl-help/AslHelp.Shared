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
    ///     A value nests deeper than <see cref="System.Text.Json.JsonSerializerOptions.MaxDepth"/> or the stack of the
    ///     thread allows.
    /// </summary>
    TooDeep,

    /// <summary>
    ///     An object sets a key twice and the settings don't allow repeated keys. Another spelling counts as the same
    ///     key, such as <c>0x1</c> for <c>1</c> in a dictionary with integer keys.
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
    ///     A value is <see langword="null"/> where <see langword="null"/> isn't allowed.
    /// </summary>
    NullNotAllowed,

    /// <summary>
    ///     A value has the wrong JSON kind, such as a string for a number.
    /// </summary>
    TypeMismatch,

    /// <summary>
    ///     A number isn't whole or has an exponent that is out of range, or a text isn't a valid number or <c>"0x"</c>
    ///     hex string.
    /// </summary>
    InvalidNumber,

    /// <summary>
    ///     A number is outside the range of its type or its <c>[Range]</c>.
    /// </summary>
    OutOfRange,

    /// <summary>
    ///     A text doesn't stand for a value of the enum.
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
    ///     A value isn't valid for System.Text.Json, a converter, a validation attribute,
    ///     <see cref="System.ComponentModel.DataAnnotations.IValidatableObject.Validate"/> or a check passed to
    ///     <see cref="OptionsReader"/>.
    /// </summary>
    InvalidValue,
}
