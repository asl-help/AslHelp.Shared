using System;
using System.Diagnostics.CodeAnalysis;

namespace AslHelp;

/// <summary>
///     Represents the outcome of an operation that returns no value.
/// </summary>
/// <remarks>
///     A result is a failure when it has an <see cref="Error"/>, so <c>default(Result)</c> is a success.
/// </remarks>
public readonly partial record struct Result
{
    private Result(ResultError error)
    {
        Error = error;
    }

    /// <summary>
    ///     Gets the error of a failure.
    /// </summary>
    /// <value>
    ///     The error of a failure, or <see langword="null"/> for a success.
    /// </value>
    public ResultError? Error { get; }

    /// <summary>
    ///     Gets a value indicating whether the result is a failure.
    /// </summary>
    [MemberNotNullWhen(true, nameof(Error))]
    public bool IsErr => Error is not null;

    /// <summary>
    ///     Gets a value indicating whether the result is a success.
    /// </summary>
    [MemberNotNullWhen(false, nameof(Error))]
    public bool IsOk => Error is null;

    /// <summary>
    ///     Returns a failed result with the specified error.
    /// </summary>
    /// <param name="error">The error of the result.</param>
    /// <returns>
    ///     A failed <see cref="Result"/> with <paramref name="error"/>.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="error"/> is <see langword="null"/>.
    /// </exception>
    public static Result Err(ResultError error)
    {
        ArgumentNullException.ThrowIfNull(error);

        return new(error);
    }

    /// <summary>
    ///     Returns a failed result with the specified error.
    /// </summary>
    /// <typeparam name="TValue">The type of the value.</typeparam>
    /// <param name="error">The error of the result.</param>
    /// <returns>
    ///     A failed <see cref="Result{TValue}"/> with <paramref name="error"/>.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="error"/> is <see langword="null"/>.
    /// </exception>
    /// <remarks>
    ///     When <typeparamref name="TValue"/> is a <see cref="ResultError"/>, both implicit conversions take an error,
    ///     so converting an error is ambiguous. This method is the way to make that failure.
    /// </remarks>
    public static Result<TValue> Err<TValue>(ResultError error)
    {
        ArgumentNullException.ThrowIfNull(error);

        return new(error);
    }

    /// <summary>
    ///     Returns a successful result.
    /// </summary>
    /// <returns>
    ///     A successful <see cref="Result"/>.
    /// </returns>
    public static Result Ok()
    {
        return default;
    }

    /// <summary>
    ///     Returns a successful result with the specified value.
    /// </summary>
    /// <typeparam name="TValue">The type of the value.</typeparam>
    /// <param name="value">The value of the result.</param>
    /// <returns>
    ///     A successful <see cref="Result{TValue}"/> with <paramref name="value"/>.
    /// </returns>
    /// <remarks>
    ///     Use this method where the implicit conversion from <typeparamref name="TValue"/> doesn't apply, such as
    ///     when <typeparamref name="TValue"/> is an interface.
    /// </remarks>
    public static Result<TValue> Ok<TValue>(TValue value)
    {
        return new(value);
    }

    /// <summary>
    ///     Throws an exception if the result is a failure.
    /// </summary>
    /// <exception cref="InvalidOperationException">
    ///     The result is a failure. The message of the exception is the message of <see cref="Error"/>.
    /// </exception>
    public void Unwrap()
    {
        if (Error is not null)
        {
            ThrowHelper.ThrowUnwrapFailed(Error);
        }
    }

    /// <summary>
    ///     Throws an exception with the specified message if the result is a failure.
    /// </summary>
    /// <param name="message">The message of the exception, which describes the success the caller expected.</param>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="message"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     The result is a failure. The message of the exception is <paramref name="message"/>, followed by the message
    ///     of the error.
    /// </exception>
    public void Expect(string message)
    {
        ArgumentNullException.ThrowIfNull(message);

        if (Error is not null)
        {
            ThrowHelper.ThrowExpectFailed(Error, message);
        }
    }

    /// <summary>
    ///     Returns the error of a failure.
    /// </summary>
    /// <returns>
    ///     The error of the result.
    /// </returns>
    /// <exception cref="InvalidOperationException">
    ///     The result is a success.
    /// </exception>
    public ResultError UnwrapErr()
    {
        if (Error is null)
        {
            ThrowHelper.ThrowUnwrapErrOnSuccess();
        }

        return Error;
    }

    /// <summary>
    ///     Returns the error of a failure, or throws an exception with the specified message for a success.
    /// </summary>
    /// <param name="message">The message of the exception, which describes the failure the caller expected.</param>
    /// <returns>
    ///     The error of the result.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="message"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     The result is a success. The message of the exception is <paramref name="message"/>.
    /// </exception>
    public ResultError ExpectErr(string message)
    {
        ArgumentNullException.ThrowIfNull(message);

        if (Error is null)
        {
            ThrowHelper.ThrowExpectErrOnSuccess(message);
        }

        return Error;
    }

    /// <summary>
    ///     Gets the error of a failure.
    /// </summary>
    /// <param name="error">
    ///     When this method returns, contains the error of a failure, or <see langword="null"/> for a success.
    /// </param>
    /// <returns>
    ///     <see langword="true"/> if the result is a failure, or <see langword="false"/> for a success.
    /// </returns>
    public bool TryUnwrapErr([NotNullWhen(true)] out ResultError? error)
    {
        error = Error;

        return error is not null;
    }

    /// <summary>
    ///     Returns a string that represents the result.
    /// </summary>
    /// <returns>
    ///     <c>Ok</c> for a success, or <c>Err:</c> followed by the message of the error for a failure.
    /// </returns>
    public override string ToString()
    {
        return Error is null ? "Ok" : $"Err: {Error.Message}";
    }

    /// <summary>
    ///     Converts the specified error to a failed result.
    /// </summary>
    /// <param name="error">The error of the result.</param>
    /// <returns>
    ///     A failed <see cref="Result"/> with <paramref name="error"/>.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="error"/> is <see langword="null"/>.
    /// </exception>
    public static implicit operator Result(ResultError error)
    {
        ArgumentNullException.ThrowIfNull(error);

        return new(error);
    }
}
