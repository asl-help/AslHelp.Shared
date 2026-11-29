using System;
using System.Diagnostics.Contracts;

namespace AslHelp;

public readonly partial record struct Result<TValue>
{
    /// <summary>
    ///     Converts the value of a success with the specified function.
    /// </summary>
    /// <typeparam name="TResult">The type of the converted value.</typeparam>
    /// <param name="selector">The function to convert the value with.</param>
    /// <returns>
    ///     A success with the converted value if this result is a success; otherwise, a failure with the error of this
    ///     result.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="selector"/> is <see langword="null"/>.
    /// </exception>
    public Result<TResult> Map<TResult>(Func<TValue, TResult> selector)
    {
        ArgumentNullException.ThrowIfNull(selector);

        if (Error is not null)
        {
            return Error;
        }

        return new Result<TResult>(selector(Value!));
    }

    /// <summary>
    ///     Converts the error of a failure with the specified function.
    /// </summary>
    /// <param name="selector">The function to convert the error with.</param>
    /// <returns>
    ///     A failure with the converted error if this result is a failure; otherwise, this result.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="selector"/> is <see langword="null"/>.
    /// </exception>
    public Result<TValue> MapErr(Func<ResultError, ResultError> selector)
    {
        ArgumentNullException.ThrowIfNull(selector);

        if (Error is null)
        {
            return this;
        }

        return selector(Error);
    }

    /// <summary>
    ///     Converts the value of a success with the specified function, or returns the specified default value for a
    ///     failure.
    /// </summary>
    /// <typeparam name="TResult">The type of the converted value.</typeparam>
    /// <param name="defaultValue">The value to return for a failure.</param>
    /// <param name="selector">The function to convert the value with.</param>
    /// <returns>
    ///     The converted value if the result is a success; otherwise, <paramref name="defaultValue"/>.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="selector"/> is <see langword="null"/>.
    /// </exception>
    public TResult MapOr<TResult>(TResult defaultValue, Func<TValue, TResult> selector)
    {
        ArgumentNullException.ThrowIfNull(selector);

        if (Error is not null)
        {
            return defaultValue;
        }

        return selector(Value!);
    }

    /// <summary>
    ///     Calls one of the specified functions, depending on whether the result is a success or a failure.
    /// </summary>
    /// <typeparam name="TResult">The type that both functions return.</typeparam>
    /// <param name="onOk">The function to call with the value of a success.</param>
    /// <param name="onErr">The function to call with the error of a failure.</param>
    /// <returns>
    ///     The value that <paramref name="onOk"/> returns if the result is a success; otherwise, the value that
    ///     <paramref name="onErr"/> returns.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="onOk"/> or <paramref name="onErr"/> is <see langword="null"/>.
    /// </exception>
    public TResult Match<TResult>(Func<TValue, TResult> onOk, Func<ResultError, TResult> onErr)
    {
        ArgumentNullException.ThrowIfNull(onOk);
        ArgumentNullException.ThrowIfNull(onErr);

        if (Error is null)
        {
            return onOk(Value!);
        }

        return onErr(Error);
    }

    /// <summary>
    ///     Returns the specified result if this result is a success.
    /// </summary>
    /// <param name="other">The result to return after a success.</param>
    /// <returns>
    ///     <paramref name="other"/> if this result is a success; otherwise, a failure with the error of this result.
    /// </returns>
    [Pure]
    public Result And(Result other)
    {
        return Error is null ? other : Error;
    }

    /// <summary>
    ///     Returns the specified result if this result is a success.
    /// </summary>
    /// <typeparam name="TResult">The type of the value of <paramref name="other"/>.</typeparam>
    /// <param name="other">The result to return after a success.</param>
    /// <returns>
    ///     <paramref name="other"/> if this result is a success; otherwise, a failure with the error of this result.
    /// </returns>
    [Pure]
    public Result<TResult> And<TResult>(Result<TResult> other)
    {
        return Error is null ? other : Error;
    }

    /// <summary>
    ///     Calls the specified function with the value of a success.
    /// </summary>
    /// <param name="continuation">The function to call with the value.</param>
    /// <returns>
    ///     The result that <paramref name="continuation"/> returns if this result is a success; otherwise, a failure
    ///     with the error of this result.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="continuation"/> is <see langword="null"/>.
    /// </exception>
    public Result AndThen(Func<TValue, Result> continuation)
    {
        ArgumentNullException.ThrowIfNull(continuation);

        if (Error is not null)
        {
            return Error;
        }

        return continuation(Value!);
    }

    /// <summary>
    ///     Calls the specified function with the value of a success.
    /// </summary>
    /// <typeparam name="TResult">The type of the value that <paramref name="continuation"/> returns.</typeparam>
    /// <param name="continuation">The function to call with the value.</param>
    /// <returns>
    ///     The result that <paramref name="continuation"/> returns if this result is a success; otherwise, a failure
    ///     with the error of this result.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="continuation"/> is <see langword="null"/>.
    /// </exception>
    public Result<TResult> AndThen<TResult>(Func<TValue, Result<TResult>> continuation)
    {
        ArgumentNullException.ThrowIfNull(continuation);

        if (Error is not null)
        {
            return Error;
        }

        return continuation(Value!);
    }

    /// <summary>
    ///     Returns the specified result if this result is a failure.
    /// </summary>
    /// <param name="other">The result to return after a failure.</param>
    /// <returns>
    ///     This result if it is a success; otherwise, <paramref name="other"/>.
    /// </returns>
    [Pure]
    public Result<TValue> Or(Result<TValue> other)
    {
        return Error is null ? this : other;
    }

    /// <summary>
    ///     Calls the specified function with the error of a failure.
    /// </summary>
    /// <param name="recovery">The function to call with the error.</param>
    /// <returns>
    ///     This result if it is a success; otherwise, the result that <paramref name="recovery"/> returns.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="recovery"/> is <see langword="null"/>.
    /// </exception>
    public Result<TValue> OrElse(Func<ResultError, Result<TValue>> recovery)
    {
        ArgumentNullException.ThrowIfNull(recovery);

        if (Error is null)
        {
            return this;
        }

        return recovery(Error);
    }

    /// <summary>
    ///     Calls the specified action with the value of a success.
    /// </summary>
    /// <param name="action">The action to call with the value.</param>
    /// <returns>
    ///     This result.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="action"/> is <see langword="null"/>.
    /// </exception>
    public Result<TValue> Inspect(Action<TValue> action)
    {
        ArgumentNullException.ThrowIfNull(action);

        if (Error is null)
        {
            action(Value!);
        }

        return this;
    }

    /// <summary>
    ///     Calls the specified action with the error of a failure.
    /// </summary>
    /// <param name="action">The action to call with the error.</param>
    /// <returns>
    ///     This result.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="action"/> is <see langword="null"/>.
    /// </exception>
    public Result<TValue> InspectErr(Action<ResultError> action)
    {
        ArgumentNullException.ThrowIfNull(action);

        if (Error is not null)
        {
            action(Error);
        }

        return this;
    }
}
