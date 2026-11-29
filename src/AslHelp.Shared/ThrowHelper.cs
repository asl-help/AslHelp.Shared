using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;

namespace AslHelp.Logging;

internal static class ThrowHelper
{
    [DoesNotReturn]
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void ThrowSinksFailedToDispose(IEnumerable<Exception> errors)
    {
        throw new AggregateException(SR.SinksFailedToDispose, errors);
    }
}
