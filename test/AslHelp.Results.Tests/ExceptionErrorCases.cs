using NUnit.Framework;
using System;
using System.Collections.Generic;

namespace AslHelp.Results.Tests;

internal static class ExceptionErrorCases
{
    // The plain error, the error with a message and a derived error, so a check for ExceptionError covers each.
    public static IEnumerable<TestCaseData> All()
    {
        yield return new TestCaseData(ExceptionError.FromException(new InvalidOperationException("kaboom")))
            .SetArgDisplayNames("plain");

        yield return new TestCaseData(ExceptionError.FromException(new InvalidOperationException("kaboom"), "Couldn't read the level."))
            .SetArgDisplayNames("with a message");

        yield return new TestCaseData(ReadError.Failed(new InvalidOperationException("kaboom"), "level.bin"))
            .SetArgDisplayNames("derived");
    }
}

internal sealed record ReadError : ExceptionError
{
    private ReadError(Exception exception, string path)
        : base(exception, $"Couldn't read '{path}': {exception.Message}")
    {
        Path = path;
    }

    public string Path { get; }

    public static ReadError Failed(Exception exception, string path)
    {
        return new(exception, path);
    }
}

internal sealed record BareError : ExceptionError
{
    private BareError(Exception exception)
        : base(exception) { }

    public static BareError Failed(Exception exception)
    {
        return new(exception);
    }
}
