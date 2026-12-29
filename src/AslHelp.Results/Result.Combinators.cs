using System;
using System.Diagnostics.Contracts;

namespace AslHelp;

public readonly partial record struct Result
{
    /// <summary>
    ///     Converts the error of a failure with the specified function.
    /// </summary>
    /// <param name="selector">The function to convert the error with.</param>
    /// <returns>
    ///     This result if it is a success, or a result with the converted error for a failure.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="selector"/> is <see langword="null"/>.
    /// </exception>
    public Result MapErr(Func<ResultError, ResultError> selector)
    {
        ArgumentNullException.ThrowIfNull(selector);

        if (Error is null)
        {
            return this;
        }

        return selector(Error);
    }

    /// <summary>
    ///     Calls one of the specified functions, depending on whether the result is a success or a failure.
    /// </summary>
    /// <typeparam name="TResult">The type that both functions return.</typeparam>
    /// <param name="onOk">The function to call for a success.</param>
    /// <param name="onErr">The function to call with the error of a failure.</param>
    /// <returns>
    ///     The value that <paramref name="onOk"/> returns if the result is a success, or the value that
    ///     <paramref name="onErr"/> returns for a failure.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="onOk"/> or <paramref name="onErr"/> is <see langword="null"/>.
    /// </exception>
    public TResult Match<TResult>(Func<TResult> onOk, Func<ResultError, TResult> onErr)
    {
        ArgumentNullException.ThrowIfNull(onOk);
        ArgumentNullException.ThrowIfNull(onErr);

        if (Error is null)
        {
            return onOk();
        }

        return onErr(Error);
    }

    /// <summary>
    ///     Returns the specified result if this result is a success.
    /// </summary>
    /// <param name="other">The result to return after a success.</param>
    /// <returns>
    ///     <paramref name="other"/> if this result is a success, or this result for a failure.
    /// </returns>
    [Pure]
    public Result And(Result other)
    {
        return Error is null ? other : this;
    }

    /// <summary>
    ///     Returns the specified result if this result is a success.
    /// </summary>
    /// <typeparam name="TResult">The type of <paramref name="other"/>'s value.</typeparam>
    /// <param name="other">The result to return after a success.</param>
    /// <returns>
    ///     <paramref name="other"/> if this result is a success, or a result with the same error for a failure.
    /// </returns>
    [Pure]
    public Result<TResult> And<TResult>(Result<TResult> other)
    {
        return Error is null ? other : Error;
    }

    /// <summary>
    ///     Calls the specified function if this result is a success.
    /// </summary>
    /// <param name="continuation">The function to call after a success.</param>
    /// <returns>
    ///     The result that <paramref name="continuation"/> returns if this result is a success, or this result for a failure.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="continuation"/> is <see langword="null"/>.
    /// </exception>
    public Result AndThen(Func<Result> continuation)
    {
        ArgumentNullException.ThrowIfNull(continuation);

        if (Error is not null)
        {
            return this;
        }

        return continuation();
    }

    /// <summary>
    ///     Calls the specified function if this result is a success.
    /// </summary>
    /// <typeparam name="TResult">The type of the value that <paramref name="continuation"/> returns.</typeparam>
    /// <param name="continuation">The function to call after a success.</param>
    /// <returns>
    ///     The result that <paramref name="continuation"/> returns if this result is a success, or a result with the
    ///     same error for a failure.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="continuation"/> is <see langword="null"/>.
    /// </exception>
    public Result<TResult> AndThen<TResult>(Func<Result<TResult>> continuation)
    {
        ArgumentNullException.ThrowIfNull(continuation);

        if (Error is not null)
        {
            return Error;
        }

        return continuation();
    }

    /// <summary>
    ///     Returns the specified result if this result is a failure.
    /// </summary>
    /// <param name="other">The result to return after a failure.</param>
    /// <returns>
    ///     This result if it is a success, or <paramref name="other"/> for a failure.
    /// </returns>
    [Pure]
    public Result Or(Result other)
    {
        return Error is null ? this : other;
    }

    /// <summary>
    ///     Calls the specified function with the error of a failure.
    /// </summary>
    /// <param name="recovery">The function to call with the error.</param>
    /// <returns>
    ///     This result if it is a success, or the result that <paramref name="recovery"/> returns for a failure.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="recovery"/> is <see langword="null"/>.
    /// </exception>
    public Result OrElse(Func<ResultError, Result> recovery)
    {
        ArgumentNullException.ThrowIfNull(recovery);

        if (Error is null)
        {
            return this;
        }

        return recovery(Error);
    }

    /// <summary>
    ///     Calls the specified action if the result is a success.
    /// </summary>
    /// <param name="action">The action to call after a success.</param>
    /// <returns>
    ///     This result.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="action"/> is <see langword="null"/>.
    /// </exception>
    public Result Inspect(Action action)
    {
        ArgumentNullException.ThrowIfNull(action);

        if (Error is null)
        {
            action();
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
    public Result InspectErr(Action<ResultError> action)
    {
        ArgumentNullException.ThrowIfNull(action);

        if (Error is not null)
        {
            action(Error);
        }

        return this;
    }
}
