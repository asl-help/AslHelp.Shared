using System;

namespace AslHelp;

/// <summary>
///     Represents a <see cref="ResultError"/> that wraps a caught exception.
/// </summary>
/// <remarks>
///     Unlike the other errors, this record isn't sealed, because a library derives from it to add context, such as
///     the file it couldn't read. <c>Unwrap</c> and <c>Expect</c> keep the exception of a derived error as the
///     <see cref="Exception.InnerException"/> too.
/// </remarks>
public record ExceptionError : ResultError
{
    private readonly string? _message;

    /// <summary>
    ///     Initializes a new instance of the <see cref="ExceptionError"/> class.
    /// </summary>
    /// <param name="exception">The exception to wrap.</param>
    /// <param name="message">The message of the error, or <see langword="null"/> for the message of the exception.</param>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="exception"/> is <see langword="null"/>.
    /// </exception>
    protected ExceptionError(Exception exception, string? message = null)
    {
        ArgumentNullException.ThrowIfNull(exception);

        Exception = exception;
        _message = message;
    }

    /// <summary>
    ///     Gets the wrapped exception.
    /// </summary>
    public Exception Exception { get; }

    /// <summary>
    ///     Gets the message of the error.
    /// </summary>
    /// <value>
    ///     The message the error was created with, or the message of the wrapped exception when it was created
    ///     without one.
    /// </value>
    public override string Message => _message ?? Exception.Message;

    /// <summary>
    ///     Creates an <see cref="ExceptionError"/> that wraps the specified exception.
    /// </summary>
    /// <param name="exception">The exception to wrap.</param>
    /// <param name="message">The message of the error, or <see langword="null"/> for the message of the exception.</param>
    /// <returns>
    ///     An <see cref="ExceptionError"/> whose message is <paramref name="message"/>, or the message of
    ///     <paramref name="exception"/> when <paramref name="message"/> is <see langword="null"/>.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="exception"/> is <see langword="null"/>.
    /// </exception>
    public static ExceptionError FromException(Exception exception, string? message = null)
    {
        return new(exception, message);
    }
}
