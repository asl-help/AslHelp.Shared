using System;
using System.IO;

namespace AslHelp.Logging.Tests;

internal sealed class ThrowingDisposeStream(Exception exception) : MemoryStream
{
    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        throw exception;
    }
}
