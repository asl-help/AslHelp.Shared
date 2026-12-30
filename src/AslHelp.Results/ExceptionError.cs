using System;

namespace AslHelp;

/// <summary>
///     Represents a <see cref="ResultError"/> that wraps a caught exception.
/// </summary>
/// <remarks>
///     Derive from this record to add context, such as the path of a file that couldn't be read.
///     <c>Unwrap</c> and <c>Expect</c> throw with the wrapped exception as the <see cref="Exception.InnerException"/>.
/// </remarks>
public record ExceptionError : ResultError
{
    private readonly string? _message;

    /// <summary>
    ///     Initializes a new instance of the <see cref="ExceptionError"/> class.
    /// </summary>
    /// <param name="exception">The exception to wrap.</param>
    /// <param name="message">The error's message, or <see langword="null"/> for the exception's message.</param>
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
    ///     Gets the message the error was created with. Without one, this is the wrapped exception's message.
    /// </summary>
    public override string Message => _message ?? Exception.Message;

    /// <summary>
    ///     Creates an <see cref="ExceptionError"/> that wraps the specified exception.
    /// </summary>
    /// <param name="exception">The exception to wrap.</param>
    /// <param name="message">The error's message, or <see langword="null"/> for the exception's message.</param>
    /// <returns>
    ///     An <see cref="ExceptionError"/> whose message is <paramref name="message"/>, or the exception's message when
    ///     <paramref name="message"/> is <see langword="null"/>.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="exception"/> is <see langword="null"/>.
    /// </exception>
    public static ExceptionError FromException(Exception exception, string? message = null)
    {
        return new(exception, message);
    }
}
