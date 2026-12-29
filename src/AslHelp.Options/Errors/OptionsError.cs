using System;
using System.Globalization;
using System.Text;

namespace AslHelp.Options.Errors;

/// <summary>
///     Represents 1 problem of a read.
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
    ///     Gets the kind of the problem.
    /// </summary>
    public OptionsErrorKind Kind { get; }

    /// <summary>
    ///     Gets the path of the value, such as <c>versions[0].hash</c>, or an empty string for the document itself.
    /// </summary>
    /// <remarks>
    ///     A key that isn't a plain name is written in brackets as a JSON string, such as <c>settings["C:\\Games"]</c>.
    ///     A key made only of digits is written the same way, such as <c>ports["80"]</c>.
    /// </remarks>
    public string Path { get; }

    /// <summary>
    ///     Gets the message that describes the problem, without its origin and position.
    /// </summary>
    public override string Message { get; }

    /// <summary>
    ///     Gets the name of the source with the problem, or an empty string for a problem without one.
    /// </summary>
    /// <remarks>
    ///     For a problem that belongs to several sources, this is the origin of every source in the read, joined by
    ///     commas.
    /// </remarks>
    public string Origin { get; private init; } = "";

    /// <summary>
    ///     Gets the 1-based line of the problem, or <see langword="null"/> for a problem without a place in JSON text,
    ///     such as a missing option in a read of several sources.
    /// </summary>
    public int? Line { get; private init; }

    /// <summary>
    ///     Gets the 1-based column of the problem in UTF-16 code units, or <see langword="null"/> for a problem without
    ///     one.
    /// </summary>
    public int? Column { get; private init; }

    /// <summary>
    ///     Creates an error for a check to return, without an origin or a position.
    /// </summary>
    /// <param name="path">The path of the value, written like <see cref="Path"/>, such as <c>targets[0].size</c>.</param>
    /// <param name="message">The message that describes the problem.</param>
    /// <returns>
    ///     An <see cref="OptionsErrorKind.InvalidValue"/> error.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="path"/> or <paramref name="message"/> is <see langword="null"/>.
    /// </exception>
    /// <remarks>
    ///     The read that runs the check adds the place of the value at <paramref name="path"/>.
    /// </remarks>
    public static OptionsError Create(string path, string message)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(message);

        return new(OptionsErrorKind.InvalidValue, path, message);
    }

    /// <summary>
    ///     Creates an error with the specified origin and position.
    /// </summary>
    /// <param name="kind">The kind of the problem.</param>
    /// <param name="path">The path of the value, written like <see cref="Path"/>, such as <c>targets[0].size</c>.</param>
    /// <param name="message">The message that describes the problem, without its origin and position.</param>
    /// <param name="origin">The name of the source with the problem, or an empty string.</param>
    /// <param name="line">The 1-based line of the problem, or <see langword="null"/>.</param>
    /// <param name="column">The 1-based column of the problem in UTF-16 code units, or <see langword="null"/>.</param>
    /// <returns>
    ///     An error of the specified kind.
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

    internal static OptionsError Syntax(string path, string reason)
    {
        return new(OptionsErrorKind.Syntax, path, Printable(reason));
    }

    internal static OptionsError TooDeep(string path, int maxDepth)
    {
        return new(OptionsErrorKind.TooDeep, path, SR.FormatTooDeep(Subject(path), maxDepth));
    }

    internal static OptionsError DuplicateKey(string path)
    {
        return new(OptionsErrorKind.DuplicateKey, path, SR.FormatDuplicateKey(Subject(path)));
    }

    internal static OptionsError UnknownKey(string path, string sectionPath, string keys)
    {
        string message = keys.Length == 0
            ? SR.FormatUnknownKeyNoOptions(Subject(path), sectionPath)
            : SR.FormatUnknownKey(Subject(path), sectionPath, keys);

        return new(OptionsErrorKind.UnknownKey, path, message);
    }

    internal static OptionsError UnknownRootKey(string path, string keys)
    {
        string message = keys.Length == 0
            ? SR.FormatUnknownRootKeyNoOptions(Subject(path))
            : SR.FormatUnknownRootKey(Subject(path), keys);

        return new(OptionsErrorKind.UnknownKey, path, message);
    }

    /// <summary>
    ///     Creates an error for a colon key that reaches into a value that isn't a section.
    /// </summary>
    internal static OptionsError ColonKeyNotSection(string path, string key, string reached)
    {
        return new(OptionsErrorKind.InvalidColonKey, path, SR.FormatColonKeyNotSection(key, reached));
    }

    internal static OptionsError ColonKeyEmptyName(string path, string key)
    {
        return new(OptionsErrorKind.InvalidColonKey, path, SR.FormatColonKeyEmptyName(key));
    }

    /// <summary>
    ///     Creates an error for a colon key that reaches the same section type twice.
    /// </summary>
    internal static OptionsError ColonKeyReentersType(string path, string key, string name)
    {
        return new(OptionsErrorKind.InvalidColonKey, path, SR.FormatColonKeyReentersType(key, name));
    }

    /// <summary>
    ///     Creates an error for a section that is spelled out and set through a colon key in 1 source.
    /// </summary>
    internal static OptionsError ColonKeyConflict(string path, string key)
    {
        return new(OptionsErrorKind.ColonKeyConflict, path, SR.FormatColonKeyConflict(Subject(path), key));
    }

    internal static OptionsError MissingRequired(string path)
    {
        return new(OptionsErrorKind.MissingRequired, path, SR.FormatMissingRequired(Subject(path)));
    }

    /// <summary>
    ///     Creates an error for a missing option that the value of a sibling requires.
    /// </summary>
    internal static OptionsError MissingRequiredWhen(string path, string deciderPath, string values)
    {
        return new(OptionsErrorKind.MissingRequired, path, SR.FormatMissingRequiredWhen(Subject(path), deciderPath, values));
    }

    /// <summary>
    ///     Creates an error for an object that doesn't set any option of a <c>[RequiredAnyOf]</c>.
    /// </summary>
    internal static OptionsError MissingAnyOf(string path, string keys)
    {
        return new(OptionsErrorKind.MissingRequired, path, SR.FormatMissingAnyOf(Subject(path), keys));
    }

    /// <summary>
    ///     Creates an error for a string marked <c>[Required]</c> that is empty or white space.
    /// </summary>
    internal static OptionsError Empty(string path)
    {
        return new(OptionsErrorKind.MissingRequired, path, SR.FormatEmpty(Subject(path)));
    }

    internal static OptionsError NullNotAllowed(string path)
    {
        return new(OptionsErrorKind.NullNotAllowed, path, SR.FormatNullNotAllowed(Subject(path)));
    }

    internal static OptionsError TypeMismatch(string path, string expected, string actual)
    {
        return new(OptionsErrorKind.TypeMismatch, path, SR.FormatTypeMismatch(Subject(path), expected, actual));
    }

    internal static OptionsError ExponentOutOfRange(string path, string number)
    {
        return new(OptionsErrorKind.InvalidNumber, path, SR.FormatExponentOutOfRange(Subject(path), Printable(number)));
    }

    /// <summary>
    ///     Creates an error for a number with a fraction where a whole number is expected.
    /// </summary>
    internal static OptionsError NotWhole(string path, string number)
    {
        return new(OptionsErrorKind.InvalidNumber, path, SR.FormatNotWhole(Subject(path), Printable(number)));
    }

    /// <summary>
    ///     Creates an error for an integer in a document that is written as a string but isn't a valid hex string.
    /// </summary>
    internal static OptionsError InvalidHex(string path, string text)
    {
        return new(OptionsErrorKind.InvalidNumber, path, SR.FormatInvalidHex(Subject(path), Printable(text)));
    }

    /// <summary>
    ///     Creates an error for an integer in a text source that is neither a whole number nor a hex string.
    /// </summary>
    internal static OptionsError InvalidWholeText(string path, string text)
    {
        return new(OptionsErrorKind.InvalidNumber, path, SR.FormatInvalidWholeText(Subject(path), Printable(text)));
    }

    /// <summary>
    ///     Creates an error for a floating-point or decimal value in a text source that isn't a number.
    /// </summary>
    internal static OptionsError InvalidNumber(string path, string text)
    {
        return new(OptionsErrorKind.InvalidNumber, path, SR.FormatInvalidNumber(Subject(path), Printable(text)));
    }

    /// <summary>
    ///     Creates an error for an integer dictionary key that is neither a whole number nor a hex string.
    /// </summary>
    internal static OptionsError InvalidKey(string path, string dictionaryPath, string key)
    {
        return new(OptionsErrorKind.InvalidNumber, path, SR.FormatInvalidKey(Subject(dictionaryPath), Printable(key)));
    }

    /// <summary>
    ///     Creates an error for a dictionary key that System.Text.Json can't convert to the key type.
    /// </summary>
    internal static OptionsError InvalidKeyOfType(string path, string dictionaryPath, string key, string keyTypeName)
    {
        return new(OptionsErrorKind.InvalidValue, path, SR.FormatInvalidKeyOfType(Subject(dictionaryPath), Printable(key), keyTypeName));
    }

    internal static OptionsError OutOfRange(string path, string bounds, string number)
    {
        return new(OptionsErrorKind.OutOfRange, path, SR.FormatOutOfRange(Subject(path), bounds, Printable(number)));
    }

    internal static OptionsError UnknownChoice(string path, string names, string text)
    {
        return new(OptionsErrorKind.UnknownChoice, path, SR.FormatUnknownChoice(Subject(path), names, Printable(text)));
    }

    internal static OptionsError InvalidLength(string path, string expected, int count)
    {
        return new(OptionsErrorKind.InvalidLength, path, SR.FormatInvalidLength(Subject(path), expected, count));
    }

    internal static OptionsError PatternMismatch(string path, string pattern)
    {
        return new(OptionsErrorKind.PatternMismatch, path, SR.FormatPatternMismatch(Subject(path), pattern));
    }

    internal static OptionsError PatternTimeout(string path, string pattern)
    {
        return new(OptionsErrorKind.PatternTimeout, path, SR.FormatPatternTimeout(Subject(path), pattern));
    }

    /// <summary>
    ///     Creates an error for a value that fails in a converter, a validation attribute or a validation method.
    /// </summary>
    internal static OptionsError InvalidValue(string path, string? message)
    {
        return new(OptionsErrorKind.InvalidValue, path, message ?? SR.FormatInvalidValue(Subject(path)));
    }

    /// <summary>
    ///     Creates an error for an invalid value of a type that System.Text.Json reads itself, such as a date.
    /// </summary>
    internal static OptionsError InvalidLeaf(string path, string expected)
    {
        return new(OptionsErrorKind.InvalidValue, path, SR.FormatInvalidLeaf(Subject(path), expected));
    }

    /// <summary>
    ///     Creates an error for a failed rule whose attribute has a message of its own.
    /// </summary>
    internal static OptionsError FromAuthor(OptionsErrorKind kind, string path, string message)
    {
        return new(kind, path, message);
    }

    internal OptionsError At(
        string origin,
        int? line,
        int? column)
    {
        return this with { Origin = origin, Line = line, Column = column };
    }

    internal static string Subject(string path)
    {
        return path.Length == 0 ? SR.TheDocument : $"'{path}'";
    }

    /// <summary>
    ///     Escapes each control character as in a JSON string, such as <c>\n</c>.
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
