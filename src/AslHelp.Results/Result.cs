using System;
using System.Diagnostics.CodeAnalysis;

namespace AslHelp;

/// <summary>
///     Represents the outcome of an action.
/// </summary>
/// <remarks>
///     A result is considered a failure when <see cref="Error"/> is not <see langword="null"/>.
///     <c>default(Result)</c> is considered a success.
/// </remarks>
public readonly partial record struct Result
{
    private Result(ResultError error)
    {
        Error = error;
    }

    /// <summary>
    ///     Gets a value indicating whether the result is a success.
    /// </summary>
    [MemberNotNullWhen(false, nameof(Error))]
    public bool IsOk => Error is null;

    /// <summary>
    ///     Gets a value indicating whether the result is a failure.
    /// </summary>
    [MemberNotNullWhen(true, nameof(Error))]
    public bool IsErr => Error is not null;

    /// <summary>
    ///     Gets the error of a failure, or <see langword="null"/> for a success.
    /// </summary>
    public ResultError? Error { get; }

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

    /// <summary>
    ///     Creates a successful result.
    /// </summary>
    /// <returns>
    ///     A successful <see cref="Result"/>.
    /// </returns>
    public static Result Ok()
    {
        return default;
    }

    /// <summary>
    ///     Creates a successful result with the specified value.
    /// </summary>
    /// <typeparam name="TValue">The type of the value.</typeparam>
    /// <param name="value">The value of the result.</param>
    /// <returns>
    ///     A successful <see cref="Result{TValue}"/> with <paramref name="value"/>.
    /// </returns>
    /// <remarks>
    ///     Use this method when implicit conversion from <typeparamref name="TValue"/> isn't possible, such as when
    ///     <typeparamref name="TValue"/> is an interface.
    /// </remarks>
    public static Result<TValue> Ok<TValue>(TValue value)
    {
        return new(value);
    }

    /// <summary>
    ///     Creates a failed result with the specified error.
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
    ///     Creates a failed result with the specified error.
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
    ///     Use this method when <typeparamref name="TValue"/> is a <see cref="ResultError"/>, because when both
    ///     implicit conversions take an error, converting is ambiguous.
    /// </remarks>
    public static Result<TValue> Err<TValue>(ResultError error)
    {
        ArgumentNullException.ThrowIfNull(error);

        return new(error);
    }

    /// <summary>
    ///     Throws an exception if the result is not a success.
    /// </summary>
    /// <exception cref="InvalidOperationException">
    ///     The result is a failure. The exception's message is the message of <see cref="Error"/>.
    /// </exception>
    public void Unwrap()
    {
        if (Error is not null)
        {
            ThrowHelper.ThrowUnwrapFailed(Error);
        }
    }

    /// <summary>
    ///     Throws an exception with the specified message if the result is not a success.
    /// </summary>
    /// <param name="message">The start of the exception's message. Describes the success the caller expected.</param>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="message"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     The result is a failure. The exception's message is <paramref name="message"/>, followed by the error's message.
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
    ///     Returns the error if the result is a failure.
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
    ///     Returns the error if the result is a failure, or throws an exception with the specified message for a success.
    /// </summary>
    /// <param name="message">The exception's message. Describes the failure the caller expected.</param>
    /// <returns>
    ///     The error of the result.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="message"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     The result is a success. The exception's message is <paramref name="message"/>.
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
    ///     The error if the result is a failure, or <see langword="null"/> for a success.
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
}
