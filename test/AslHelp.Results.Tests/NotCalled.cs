using NUnit.Framework;

namespace AslHelp.Results.Tests;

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
