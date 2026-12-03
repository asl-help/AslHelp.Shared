using System;
using System.Runtime.CompilerServices;

namespace AslHelp.Options.Reading;

/// <summary>
///     Checks the stack space of the current thread before a check or a write recurses into a nested value.
/// </summary>
/// <remarks>
///     A <see cref="System.Text.Json.JsonSerializerOptions.MaxDepth"/> up to <see cref="int.MaxValue"/> lets a value nest
///     deeper than the stack of the thread allows. A recursion past the stack ends the process with a
///     <see cref="StackOverflowException"/> that can't be caught, so the read reports such a value as nested too deep.
/// </remarks>
internal static class ExecutionStack
{
    /// <summary>
    ///     Returns whether the current thread has enough stack left to recurse 1 level deeper.
    /// </summary>
    public static bool IsSufficient()
    {
        // Catches the exception because RuntimeHelpers.TryEnsureSufficientExecutionStack doesn't exist on .NET Framework
        // and .NET Standard 2.0. It's only thrown when the stack runs out.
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
