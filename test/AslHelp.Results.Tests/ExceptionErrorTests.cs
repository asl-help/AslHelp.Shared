using NUnit.Framework;
using System;

namespace AslHelp.Results.Tests;

[TestFixture]
public class ExceptionErrorTests
{
    // The error takes the exception's own message.
    [Test]
    public void Message_FromException_IsTheExceptionsMessage()
    {
        var error = ExceptionError.FromException(new InvalidOperationException("kaboom"));

        Assert.That(error.Message, Is.EqualTo("kaboom"));
    }

    // The wrapped exception stays reachable, so a throw later can keep its stack trace.
    [Test]
    public void Exception_Always_IsTheWrappedException()
    {
        InvalidOperationException exception = new("kaboom");
        var error = ExceptionError.FromException(exception);

        Assert.That(error.Exception, Is.SameAs(exception));
    }

    // FromException refuses a null exception.
    [Test]
    public void FromException_WithNullException_Throws()
    {
        Assert.That(
            static () => ExceptionError.FromException(null!),
            Throws.ArgumentNullException.With.Property(nameof(ArgumentNullException.ParamName)).EqualTo("exception"));
    }

    // ToString prints the error's own full type name with the exception's message.
    [Test]
    public void ToString_Always_PrintsErrorTypeAndMessage()
    {
        var error = ExceptionError.FromException(new InvalidOperationException("kaboom"));

        Assert.That(error.ToString(), Is.EqualTo("AslHelp.ExceptionError: kaboom"));
    }
}
