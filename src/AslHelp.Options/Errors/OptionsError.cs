using System;
using System.Globalization;
using System.Text;

namespace AslHelp.Options.Errors;

/// <summary>
///     Represents 1 problem in a source that <see cref="OptionsReader"/> read.
/// </summary>
public sealed record OptionsError : ResultError
{
    private OptionsError(
        OptionsErrorKind kind,
        string path,
        string message)
    {
        Kind = kind;
        Path = path;
        Message = message;
    }

    /// <summary>
    ///     Gets the 1-based column of the problem in UTF-16 units, or <see langword="null"/> when the problem doesn't
    ///     have a position. That's the case for a source that isn't JSON text or bytes and for a problem that belongs to
    ///     several sources, such as a missing option in a read with overrides.
    /// </summary>
    public int? Column { get; private init; }

    /// <summary>
    ///     Gets the kind of the problem.
    /// </summary>
    public OptionsErrorKind Kind { get; }

    /// <summary>
    ///     Gets the 1-based line of the problem, or <see langword="null"/> when the problem doesn't have a position.
    ///     That's the case for a source that isn't JSON text or bytes and for a problem that belongs to several sources,
    ///     such as a missing option in a read with overrides.
    /// </summary>
    public int? Line { get; private init; }

    /// <summary>
    ///     Gets the message that describes the problem, without the origin and the position.
    /// </summary>
    public override string Message { get; }

    /// <summary>
    ///     Gets the origin of the source that the value came from.
    /// </summary>
    /// <remarks>
    ///     For a problem that doesn't belong to a single source, such as a missing option in a read with overrides, it's
    ///     every origin of the read, joined by commas.
    /// </remarks>
    public string Origin { get; private init; } = "";

    /// <summary>
    ///     Gets the path of the value, such as <c>versions[0].hash</c>, or an empty string for the document itself.
    /// </summary>
    /// <remarks>
    ///     A key that isn't a plain name is written in brackets as a JSON string, such as <c>settings["C:\\Games"]</c>.
    ///     So is a key made only of digits, which keeps the dictionary key <c>ports["80"]</c> apart from the list index
    ///     <c>ports[80]</c>.
    /// </remarks>
    public string Path { get; }

    /// <summary>
    ///     Creates an <see cref="OptionsErrorKind.InvalidValue"/> error for a check to return. The read sets its origin
    ///     and position.
    /// </summary>
    /// <param name="path">The path of the value, written like <see cref="Path"/>, such as <c>targets[0].size</c>.</param>
    /// <param name="message">The message that describes the problem.</param>
    /// <returns>
    ///     The error.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="path"/> or <paramref name="message"/> is <see langword="null"/>.
    /// </exception>
    public static OptionsError Create(string path, string message)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(message);

        return new(OptionsErrorKind.InvalidValue, path, message);
    }

    /// <summary>
    ///     Creates an error at a given origin and position.
    /// </summary>
    /// <param name="kind">The kind of the problem.</param>
    /// <param name="path">The path of the value, written like <see cref="Path"/>, such as <c>targets[0].size</c>.</param>
    /// <param name="message">The message that describes the problem, without the origin and the position.</param>
    /// <param name="origin">The name of the source that the value came from, or an empty string.</param>
    /// <param name="line">The 1-based line of the problem, or <see langword="null"/>.</param>
    /// <param name="column">The 1-based column of the problem in UTF-16 units, or <see langword="null"/>.</param>
    /// <returns>
    ///     The error.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="path"/>, <paramref name="message"/> or <paramref name="origin"/> is <see langword="null"/>.
    /// </exception>
    public static OptionsError Create(OptionsErrorKind kind, string path, string message, string origin, int? line, int? column)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(message);
        ArgumentNullException.ThrowIfNull(origin);

        return new(kind, path, message) { Origin = origin, Line = line, Column = column };
    }

    internal OptionsError At(
        string origin,
        int? line,
        int? column)
    {
        return this with { Origin = origin, Line = line, Column = column };
    }

    /// <summary>
    ///     The text isn't valid JSON.
    /// </summary>
    internal static OptionsError Syntax(string path, string reason)
    {
        return new(OptionsErrorKind.Syntax, path, Printable(reason));
    }

    /// <summary>
    ///     A value nests deeper than the limit.
    /// </summary>
    internal static OptionsError TooDeep(string path, int maxDepth)
    {
        return new(OptionsErrorKind.TooDeep, path, SR.FormatTooDeep(Subject(path), maxDepth));
    }

    /// <summary>
    ///     An object sets a key twice and the settings don't allow repeated keys.
    /// </summary>
    internal static OptionsError DuplicateKey(string path)
    {
        return new(OptionsErrorKind.DuplicateKey, path, SR.FormatDuplicateKey(Subject(path)));
    }

    /// <summary>
    ///     A key in a section isn't an option of that section.
    /// </summary>
    internal static OptionsError UnknownKey(string path, string sectionPath, string keys)
    {
        string message = keys.Length == 0
            ? SR.FormatUnknownKeyNoOptions(Subject(path), sectionPath)
            : SR.FormatUnknownKey(Subject(path), sectionPath, keys);

        return new(OptionsErrorKind.UnknownKey, path, message);
    }

    /// <summary>
    ///     A root key isn't an option of the document.
    /// </summary>
    internal static OptionsError UnknownRootKey(string path, string keys)
    {
        string message = keys.Length == 0
            ? SR.FormatUnknownRootKeyNoOptions(Subject(path))
            : SR.FormatUnknownRootKey(Subject(path), keys);

        return new(OptionsErrorKind.UnknownKey, path, message);
    }

    /// <summary>
    ///     A colon key reaches into a value that isn't a section.
    /// </summary>
    internal static OptionsError ColonKeyNotSection(string path, string key, string reached)
    {
        return new(OptionsErrorKind.InvalidColonKey, path, SR.FormatColonKeyNotSection(key, reached));
    }

    /// <summary>
    ///     A colon key has an empty name.
    /// </summary>
    internal static OptionsError ColonKeyEmptyName(string path, string key)
    {
        return new(OptionsErrorKind.InvalidColonKey, path, SR.FormatColonKeyEmptyName(key));
    }

    /// <summary>
    ///     A colon key reaches the same section type twice.
    /// </summary>
    internal static OptionsError ColonKeyReentersType(string path, string key, string name)
    {
        return new(OptionsErrorKind.InvalidColonKey, path, SR.FormatColonKeyReentersType(key, name));
    }

    /// <summary>
    ///     A section is spelled out and set through a colon key in 1 source.
    /// </summary>
    internal static OptionsError ColonKeyConflict(string path, string key)
    {
        return new(OptionsErrorKind.ColonKeyConflict, path, SR.FormatColonKeyConflict(Subject(path), key));
    }

    /// <summary>
    ///     A required option is missing.
    /// </summary>
    internal static OptionsError MissingRequired(string path)
    {
        return new(OptionsErrorKind.MissingRequired, path, SR.FormatMissingRequired(Subject(path)));
    }

    /// <summary>
    ///     An option that the value of a sibling requires is missing.
    /// </summary>
    internal static OptionsError MissingRequiredWhen(string path, string deciderPath, string values)
    {
        return new(OptionsErrorKind.MissingRequired, path, SR.FormatMissingRequiredWhen(Subject(path), deciderPath, values));
    }

    /// <summary>
    ///     An object doesn't set any option of a <c>[RequiredAnyOf]</c>.
    /// </summary>
    internal static OptionsError MissingAnyOf(string path, string keys)
    {
        return new(OptionsErrorKind.MissingRequired, path, SR.FormatMissingAnyOf(Subject(path), keys));
    }

    /// <summary>
    ///     A string marked <c>[Required]</c> is empty or white space.
    /// </summary>
    internal static OptionsError Empty(string path)
    {
        return new(OptionsErrorKind.MissingRequired, path, SR.FormatEmpty(Subject(path)));
    }

    /// <summary>
    ///     A value is null where null isn't allowed.
    /// </summary>
    internal static OptionsError NullNotAllowed(string path)
    {
        return new(OptionsErrorKind.NullNotAllowed, path, SR.FormatNullNotAllowed(Subject(path)));
    }

    /// <summary>
    ///     A value has the wrong JSON kind.
    /// </summary>
    internal static OptionsError TypeMismatch(string path, string expected, string actual)
    {
        return new(OptionsErrorKind.TypeMismatch, path, SR.FormatTypeMismatch(Subject(path), expected, actual));
    }

    /// <summary>
    ///     A number has an exponent past the range the reader takes.
    /// </summary>
    internal static OptionsError ExponentOutOfRange(string path, string number)
    {
        return new(OptionsErrorKind.InvalidNumber, path, SR.FormatExponentOutOfRange(Subject(path), Printable(number)));
    }

    /// <summary>
    ///     A number for an integer has a fraction.
    /// </summary>
    internal static OptionsError NotWhole(string path, string number)
    {
        return new(OptionsErrorKind.InvalidNumber, path, SR.FormatNotWhole(Subject(path), Printable(number)));
    }

    /// <summary>
    ///     A text for an integer isn't a number or hex string that the integer takes.
    /// </summary>
    internal static OptionsError InvalidHex(string path, string text)
    {
        return new(OptionsErrorKind.InvalidNumber, path, SR.FormatInvalidHex(Subject(path), Printable(text)));
    }

    /// <summary>
    ///     A text source value for an integer is neither a whole number nor a hex string.
    /// </summary>
    internal static OptionsError InvalidWholeText(string path, string text)
    {
        return new(OptionsErrorKind.InvalidNumber, path, SR.FormatInvalidWholeText(Subject(path), Printable(text)));
    }

    /// <summary>
    ///     A text for a floating-point number isn't a number.
    /// </summary>
    internal static OptionsError InvalidNumber(string path, string text)
    {
        return new(OptionsErrorKind.InvalidNumber, path, SR.FormatInvalidNumber(Subject(path), Printable(text)));
    }

    /// <summary>
    ///     An integer dictionary key isn't a whole number or hex string.
    /// </summary>
    internal static OptionsError InvalidKey(string path, string dictionaryPath, string key)
    {
        return new(OptionsErrorKind.InvalidNumber, path, SR.FormatInvalidKey(Subject(dictionaryPath), Printable(key)));
    }

    /// <summary>
    ///     A dictionary key that System.Text.Json converts doesn't read as the key type.
    /// </summary>
    internal static OptionsError InvalidKeyOfType(string path, string dictionaryPath, string key, string keyTypeName)
    {
        return new(OptionsErrorKind.InvalidValue, path, SR.FormatInvalidKeyOfType(Subject(dictionaryPath), Printable(key), keyTypeName));
    }

    /// <summary>
    ///     A number is outside its bounds.
    /// </summary>
    internal static OptionsError OutOfRange(string path, string bounds, string number)
    {
        return new(OptionsErrorKind.OutOfRange, path, SR.FormatOutOfRange(Subject(path), bounds, Printable(number)));
    }

    /// <summary>
    ///     A text isn't a name or alias of the enum.
    /// </summary>
    internal static OptionsError UnknownChoice(string path, string names, string text)
    {
        return new(OptionsErrorKind.UnknownChoice, path, SR.FormatUnknownChoice(Subject(path), names, Printable(text)));
    }

    /// <summary>
    ///     A string, list or dictionary has too few or too many characters, items or entries.
    /// </summary>
    internal static OptionsError InvalidLength(string path, string expected, int count)
    {
        return new(OptionsErrorKind.InvalidLength, path, SR.FormatInvalidLength(Subject(path), expected, count));
    }

    /// <summary>
    ///     A string doesn't match its pattern.
    /// </summary>
    internal static OptionsError PatternMismatch(string path, string pattern)
    {
        return new(OptionsErrorKind.PatternMismatch, path, SR.FormatPatternMismatch(Subject(path), pattern));
    }

    /// <summary>
    ///     A match against the pattern ran past its time limit.
    /// </summary>
    internal static OptionsError PatternTimeout(string path, string pattern)
    {
        return new(OptionsErrorKind.PatternTimeout, path, SR.FormatPatternTimeout(Subject(path), pattern));
    }

    /// <summary>
    ///     A converter, a validation attribute or IValidatableObject.Validate found the value invalid, with its own message.
    /// </summary>
    internal static OptionsError InvalidValue(string path, string? message)
    {
        return new(OptionsErrorKind.InvalidValue, path, message ?? SR.FormatInvalidValue(Subject(path)));
    }

    /// <summary>
    ///     A value that System.Text.Json reads itself isn't valid for its type.
    /// </summary>
    internal static OptionsError InvalidLeaf(string path, string expected)
    {
        return new(OptionsErrorKind.InvalidValue, path, SR.FormatInvalidLeaf(Subject(path), expected));
    }

    /// <summary>
    ///     A rule failed with the message that the author set on the attribute.
    /// </summary>
    internal static OptionsError FromAuthor(OptionsErrorKind kind, string path, string message)
    {
        return new(kind, path, message);
    }

    internal static string Subject(string path)
    {
        return path.Length == 0 ? SR.TheDocument : $"'{path}'";
    }

    /// <summary>
    ///     Returns the text with each control character escaped as in a JSON string, such as <c>\n</c>.
    /// </summary>
    internal static string Printable(string text)
    {
        int first = 0;

        while (first < text.Length && !char.IsControl(text[first]))
        {
            first++;
        }

        if (first == text.Length)
        {
            return text;
        }

        StringBuilder builder = new(text, 0, first, text.Length + 8);

        for (int i = first; i < text.Length; i++)
        {
            _ = text[i] switch
            {
                '\n' => builder.Append("\\n"),
                '\r' => builder.Append("\\r"),
                '\t' => builder.Append("\\t"),
                char c when char.IsControl(c) => builder.Append("\\u").Append(((int)c).ToString("X4", CultureInfo.InvariantCulture)),
                char c => builder.Append(c),
            };
        }

        return builder.ToString();
    }
}
