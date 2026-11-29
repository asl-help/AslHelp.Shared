using System;

namespace AslHelp;

/// <summary>
///     Represents a <see cref="ResultError"/> that wraps a caught exception.
/// </summary>
public sealed record ExceptionError : ResultError
{
    private ExceptionError(Exception exception)
    {
        Exception = exception;
    }

    /// <summary>
    ///     Gets the wrapped exception.
    /// </summary>
    public Exception Exception { get; }

    /// <summary>
    ///     Gets the message of the wrapped exception.
    /// </summary>
    public override string Message => Exception.Message;

    /// <summary>
    ///     Creates an <see cref="ExceptionError"/> that wraps the specified exception.
    /// </summary>
    /// <param name="exception">The exception to wrap.</param>
    /// <returns>
    ///     An <see cref="ExceptionError"/> whose message is the message of <paramref name="exception"/>.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="exception"/> is <see langword="null"/>.
    /// </exception>
    public static ExceptionError FromException(Exception exception)
    {
        ArgumentNullException.ThrowIfNull(exception);

        return new(exception);
    }
}
