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

    [Test]
    public void Message_FromExceptionWithAMessage_IsTheGivenMessage()
    {
        var error = ExceptionError.FromException(new InvalidOperationException("kaboom"), "Couldn't read the level.");

        Assert.That(error.Message, Is.EqualTo("Couldn't read the level."));
    }

    // The wrapped exception stays reachable, so a throw later can keep its stack trace.
    [Test]
    public void Exception_Always_IsTheWrappedException()
    {
        InvalidOperationException exception = new("kaboom");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(ExceptionError.FromException(exception).Exception, Is.SameAs(exception));
            Assert.That(ExceptionError.FromException(exception, "message").Exception, Is.SameAs(exception));
        }
    }

    // FromException refuses a null exception.
    [Test]
    public void FromException_WithNullException_Throws()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(
                static () => ExceptionError.FromException(null!),
                Throws.ArgumentNullException.With.Property(nameof(ArgumentNullException.ParamName)).EqualTo("exception"));

            Assert.That(
                static () => ExceptionError.FromException(null!, "message"),
                Throws.ArgumentNullException.With.Property(nameof(ArgumentNullException.ParamName)).EqualTo("exception"));
        }
    }

    [Test]
    public void FromException_WithNullMessage_TakesTheExceptionsMessage()
    {
        var error = ExceptionError.FromException(new InvalidOperationException("kaboom"), message: null);

        Assert.That(error.Message, Is.EqualTo("kaboom"));
    }

    // A library derives from ExceptionError to add its own context to the message and to the error.
    [Test]
    public void DerivedError_WithContext_KeepsTheContextTheExceptionAndTheMessage()
    {
        InvalidOperationException exception = new("kaboom");
        var error = ReadError.Failed(exception, "level.bin");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(error.Path, Is.EqualTo("level.bin"));
            Assert.That(error.Exception, Is.SameAs(exception));
            Assert.That(error.Message, Is.EqualTo("Couldn't read 'level.bin': kaboom"));
            Assert.That(error.ToString(), Is.EqualTo("AslHelp.Results.Tests.ReadError: Couldn't read 'level.bin': kaboom"));
        }
    }

    [Test]
    public void DerivedError_WithoutAMessage_TakesTheExceptionsMessage()
    {
        var error = BareError.Failed(new InvalidOperationException("kaboom"));

        Assert.That(error.Message, Is.EqualTo("kaboom"));
    }

    // ToString prints the error's own full type name with the exception's message.
    [Test]
    public void ToString_Always_PrintsErrorTypeAndMessage()
    {
        var error = ExceptionError.FromException(new InvalidOperationException("kaboom"));

        Assert.That(error.ToString(), Is.EqualTo("AslHelp.ExceptionError: kaboom"));
    }
}
