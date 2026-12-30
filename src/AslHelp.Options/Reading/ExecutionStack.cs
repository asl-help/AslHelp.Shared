using System;
using System.Runtime.CompilerServices;

namespace AslHelp.Options.Reading;

/// <summary>
///     Checks the stack space of the current thread, because a stack overflow ends the process and can't be caught.
/// </summary>
internal static class ExecutionStack
{
    public static bool IsSufficient()
    {
        // Uses the exception, because .NET Framework and .NET Standard 2.0 don't have `TryEnsureSufficientExecutionStack`.
        try
        {
            RuntimeHelpers.EnsureSufficientExecutionStack();
            return true;
        }
        catch (InsufficientExecutionStackException)
        {
            return false;
        }
    }
}
