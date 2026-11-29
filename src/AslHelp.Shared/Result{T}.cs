using System;
using System.Diagnostics.CodeAnalysis;
using System.Diagnostics.Contracts;

namespace AslHelp;

/// <summary>
///     Represents the outcome of an operation that returns a <typeparamref name="TValue"/> on success.
/// </summary>
/// <typeparam name="TValue">The type of the value.</typeparam>
/// <remarks>
///     A result is a failure when it has an <see cref="Error"/>, so <c>default(Result&lt;TValue&gt;)</c> is a success
///     whose value is <c>default(TValue)</c>.
/// </remarks>
public readonly partial record struct Result<TValue>
{
    internal Result(TValue value)
    {
        Value = value;
        Error = null;
    }

    private Result(ResultError error)
    {
        Value = default;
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
    ///     Gets the value of a success.
    /// </summary>
    /// <value>
    ///     The value of a success, or the default value of <typeparamref name="TValue"/> for a failure.
    /// </value>
    /// <remarks>
    ///     <see cref="IsOk"/> doesn't mark this property as not <see langword="null"/>, because a success can have a
    ///     <see langword="null"/> value where <typeparamref name="TValue"/> allows one.
    /// </remarks>
    public TValue? Value { get; }

    /// <summary>
    ///     Returns the value of a success.
    /// </summary>
    /// <returns>
    ///     The value of the result.
    /// </returns>
    /// <exception cref="InvalidOperationException">
    ///     The result is a failure. The message of the exception is the message of <see cref="Error"/>.
    /// </exception>
    public TValue Unwrap()
    {
        if (Error is not null)
        {
            ThrowHelper.ThrowUnwrapFailed(Error);
        }

        return Value!;
    }

    /// <summary>
    ///     Returns the value of a success, or throws an exception with the specified message for a failure.
    /// </summary>
    /// <param name="message">The message of the exception, which describes the success the caller expected.</param>
    /// <returns>
    ///     The value of the result.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="message"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     The result is a failure. The message of the exception is <paramref name="message"/>, followed by the message
    ///     of the error.
    /// </exception>
    public TValue Expect(string message)
    {
        ArgumentNullException.ThrowIfNull(message);

        if (Error is not null)
        {
            ThrowHelper.ThrowExpectFailed(Error, message);
        }

        return Value!;
    }

    /// <summary>
    ///     Returns the value of a success, or the specified default value for a failure.
    /// </summary>
    /// <param name="defaultValue">The value to return for a failure.</param>
    /// <returns>
    ///     The value of the result if it is a success; otherwise, <paramref name="defaultValue"/>.
    /// </returns>
    [Pure]
    public TValue UnwrapOr(TValue defaultValue)
    {
        return Error is null ? Value! : defaultValue;
    }

    /// <summary>
    ///     Returns the value of a success, or the default value of <typeparamref name="TValue"/> for a failure.
    /// </summary>
    /// <returns>
    ///     The value of the result if it is a success; otherwise, the default value of <typeparamref name="TValue"/>.
    /// </returns>
    [Pure]
    public TValue? UnwrapOrDefault()
    {
        return Value;
    }

    /// <summary>
    ///     Returns the value of a success, or converts the error of a failure with the specified function.
    /// </summary>
    /// <param name="errorSelector">The function to convert the error to a value with.</param>
    /// <returns>
    ///     The value of the result if it is a success; otherwise, the value that <paramref name="errorSelector"/>
    ///     returns.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="errorSelector"/> is <see langword="null"/>.
    /// </exception>
    public TValue UnwrapOrElse(Func<ResultError, TValue> errorSelector)
    {
        ArgumentNullException.ThrowIfNull(errorSelector);

        if (Error is null)
        {
            return Value!;
        }

        return errorSelector(Error);
    }

    /// <summary>
    ///     Gets the value of a success.
    /// </summary>
    /// <param name="value">
    ///     When this method returns, contains the value of a success, or the default value of
    ///     <typeparamref name="TValue"/> for a failure.
    /// </param>
    /// <returns>
    ///     <see langword="true"/> if the result is a success; otherwise, <see langword="false"/>.
    /// </returns>
    public bool TryUnwrap([MaybeNullWhen(false)] out TValue value)
    {
        value = Value;

        return Error is null;
    }

    /// <summary>
    ///     Gets the value of a success or the error of a failure.
    /// </summary>
    /// <param name="value">
    ///     When this method returns, contains the value of a success, or the default value of
    ///     <typeparamref name="TValue"/> for a failure.
    /// </param>
    /// <param name="error">
    ///     When this method returns, contains the error of a failure, or <see langword="null"/> for a success.
    /// </param>
    /// <returns>
    ///     <see langword="true"/> if the result is a success; otherwise, <see langword="false"/>.
    /// </returns>
    public bool TryUnwrap(
        [MaybeNullWhen(false)] out TValue value,
        [NotNullWhen(false)] out ResultError? error)
    {
        value = Value;
        error = Error;

        return error is null;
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
    ///     The result is a success. The message of the exception is <paramref name="message"/>, followed by the value.
    /// </exception>
    public ResultError ExpectErr(string message)
    {
        ArgumentNullException.ThrowIfNull(message);

        if (Error is null)
        {
            ThrowHelper.ThrowExpectErrOnSuccess($"{message}: {Value}");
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
    ///     <see langword="true"/> if the result is a failure; otherwise, <see langword="false"/>.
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
    ///     <c>Ok:</c> followed by the value for a success, or <c>Err:</c> followed by the message of the error for a
    ///     failure.
    /// </returns>
    public override string ToString()
    {
        return Error is null ? $"Ok: {Value}" : $"Err: {Error.Message}";
    }

    /// <summary>
    ///     Converts the specified value to a successful result.
    /// </summary>
    /// <param name="value">The value of the result.</param>
    /// <returns>
    ///     A successful <see cref="Result{TValue}"/> with <paramref name="value"/>.
    /// </returns>
    /// <remarks>
    ///     C# doesn't apply this conversion when <typeparamref name="TValue"/> is an interface, so a method that
    ///     returns <c>Result&lt;IReadOnlyList&lt;int&gt;&gt;</c> returns <c>Result.Ok(value)</c> instead.
    /// </remarks>
    public static implicit operator Result<TValue>(TValue value)
    {
        return new(value);
    }

    /// <summary>
    ///     Converts the specified error to a failed result.
    /// </summary>
    /// <param name="error">The error of the result.</param>
    /// <returns>
    ///     A failed <see cref="Result{TValue}"/> with <paramref name="error"/>.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="error"/> is <see langword="null"/>.
    /// </exception>
    public static implicit operator Result<TValue>(ResultError error)
    {
        ArgumentNullException.ThrowIfNull(error);

        return new(error);
    }
}
