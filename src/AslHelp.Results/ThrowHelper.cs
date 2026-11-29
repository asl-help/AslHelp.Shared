using System;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;

namespace AslHelp;

internal static class ThrowHelper
{
    [DoesNotReturn]
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void ThrowUnwrapFailed(ResultError error)
    {
        throw new InvalidOperationException(error.Message, (error as ExceptionError)?.Exception);
    }

    [DoesNotReturn]
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void ThrowUnwrapErrOnSuccess()
    {
        throw new InvalidOperationException(SR.UnwrapErrOnSuccess);
    }

    [DoesNotReturn]
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void ThrowExpectFailed(ResultError error, string message)
    {
        throw new InvalidOperationException($"{message}: {error.Message}", (error as ExceptionError)?.Exception);
    }

    [DoesNotReturn]
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void ThrowExpectErrOnSuccess(string message)
    {
        throw new InvalidOperationException(message);
    }
}
