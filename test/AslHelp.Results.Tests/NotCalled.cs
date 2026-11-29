using NUnit.Framework;

namespace AslHelp.Results.Tests;

// Stands in for a function or action that a method must not call, and fails the test when it's called anyway.
internal static class NotCalled
{
    public static void Action()
    {
        throw new AssertionException("The action was called.");
    }

    public static void Action<T>(T _)
    {
        throw new AssertionException("The action was called.");
    }

    public static TResult Function<TResult>()
    {
        throw new AssertionException("The function was called.");
    }

    public static TResult Function<T, TResult>(T _)
    {
        throw new AssertionException("The function was called.");
    }
}
