using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;

namespace AslHelp.Logging;

internal static class ThrowHelper
{
    [DoesNotReturn]
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void ThrowPathNotSeekable(string path)
    {
        throw new NotSupportedException(SR.FormatPathNotSeekable(path));
    }

    [DoesNotReturn]
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void ThrowStreamNotWritable(string paramName)
    {
        throw new ArgumentException(SR.StreamNotWritable, paramName);
    }

    [DoesNotReturn]
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void ThrowTimeoutNegative(TimeSpan timeout, string paramName)
    {
        throw new ArgumentOutOfRangeException(paramName, timeout, SR.TimeoutNegative);
    }

    [DoesNotReturn]
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void ThrowSinksFailedToDispose(IEnumerable<Exception> errors)
    {
        throw new AggregateException(SR.SinksFailedToDispose, errors);
    }
}
