using NUnit.Framework;
using System;

namespace AslHelp.Results.Tests;

[TestFixture]
public partial class ResultTests
{
    private static readonly Result _failure = TestError.Failed("boom");

    // Ok() is a success with no error.
    [Test]
    public void Ok_Always_IsOk()
    {
        var result = Result.Ok();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.IsOk, Is.True);
            Assert.That(result.IsErr, Is.False);
            Assert.That(result.Error, Is.Null);
        }
    }

    // A default Result is a success, since only an error makes a failure.
    [Test]
    public void Default_Always_IsOk()
    {
        Result result = default;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.IsOk, Is.True);
            Assert.That(result.IsErr, Is.False);
        }
    }

    // An error converts to a failed result on its own.
    [Test]
    public void ImplicitConversion_FromError_IsErr()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(_failure.IsErr, Is.True);
            Assert.That(_failure.IsOk, Is.False);
            Assert.That(_failure.Error!.Message, Is.EqualTo("boom"));
        }
    }

    // The implicit conversion refuses a null error instead of building a failure that reports nothing.
    [Test]
    public void ImplicitConversion_FromNullError_Throws()
    {
        ResultError error = null!;

        Assert.That(() => (Result)error, Throws.ArgumentNullException.With.Property(nameof(ArgumentNullException.ParamName)).EqualTo("error"));
    }

    [Test]
    public void Err_WithError_IsErrWithTheError()
    {
        var error = TestError.Failed("boom");
        var result = Result.Err(error);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.IsErr, Is.True);
            Assert.That(result.Error, Is.SameAs(error));
        }
    }

    [Test]
    public void Err_WithNullError_Throws()
    {
        Assert.That(
            static () => Result.Err(null!),
            Throws.ArgumentNullException.With.Property(nameof(ArgumentNullException.ParamName)).EqualTo("error"));
    }

    [Test]
    public void ErrOfT_WithError_IsErrWithTheError()
    {
        var error = TestError.Failed("boom");
        var result = Result.Err<int>(error);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.IsErr, Is.True);
            Assert.That(result.Error, Is.SameAs(error));
            Assert.That(result.Value, Is.Zero);
        }
    }

    [Test]
    public void ErrOfT_WithNullError_Throws()
    {
        Assert.That(
            static () => Result.Err<int>(null!),
            Throws.ArgumentNullException.With.Property(nameof(ArgumentNullException.ParamName)).EqualTo("error"));
    }

    // Err and Ok tell a failure from a success when the value is itself an error, which the conversion can't.
    [Test]
    public void ErrAndOk_OfAResultOfError_TellFailureFromSuccess()
    {
        ResultError error = TestError.Failed("boom");

        var failure = Result.Err<ResultError>(error);
        var success = Result.Ok(error);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(failure.IsErr, Is.True);
            Assert.That(failure.Error, Is.SameAs(error));
            Assert.That(failure.Value, Is.Null);
            Assert.That(success.IsOk, Is.True);
            Assert.That(success.Value, Is.SameAs(error));
        }
    }

    // Ok(value) is a success with the value.
    [Test]
    public void OkOfT_WithValue_IsOkWithTheValue()
    {
        var result = Result.Ok(42);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.IsOk, Is.True);
            Assert.That(result.Value, Is.EqualTo(42));
            Assert.That(result.Error, Is.Null);
        }
    }

    // Unwrap on a success returns without throwing.
    [Test]
    public void Unwrap_OnOk_DoesNotThrow()
    {
        Assert.That(static () => Result.Ok().Unwrap(), Throws.Nothing);
    }

    // Unwrap on a failure throws with the error's own message.
    [Test]
    public void Unwrap_OnErr_ThrowsWithTheErrorMessage()
    {
        Assert.That(static () => _failure.Unwrap(), Throws.InvalidOperationException.With.Message.EqualTo("boom"));
    }

    // Unwrap keeps the exception of an ExceptionError as the inner exception, so its stack trace survives.
    [Test]
    public void Unwrap_OnExceptionError_KeepsTheException()
    {
        InvalidOperationException exception = new("kaboom");
        Result result = ExceptionError.FromException(exception);

        Assert.That(
            result.Unwrap,
            Throws.InvalidOperationException
                .With.Message.EqualTo("kaboom")
                .And.InnerException.SameAs(exception));
    }

    [TestCaseSource(typeof(ExceptionErrorCases), nameof(ExceptionErrorCases.All))]
    public void Unwrap_OnAnyExceptionError_KeepsTheException(ExceptionError error)
    {
        Result result = error;

        Assert.That(
            result.Unwrap,
            Throws.InvalidOperationException
                .With.Message.EqualTo(error.Message)
                .And.InnerException.SameAs(error.Exception));
    }

    [TestCaseSource(typeof(ExceptionErrorCases), nameof(ExceptionErrorCases.All))]
    public void Expect_OnAnyExceptionError_KeepsTheException(ExceptionError error)
    {
        Result result = error;

        Assert.That(
            () => result.Expect("Reading"),
            Throws.InvalidOperationException
                .With.Message.EqualTo($"Reading: {error.Message}")
                .And.InnerException.SameAs(error.Exception));
    }

    // UnwrapErr returns the error of a failure.
    [Test]
    public void UnwrapErr_OnErr_ReturnsTheError()
    {
        Assert.That(_failure.UnwrapErr().Message, Is.EqualTo("boom"));
    }

    // UnwrapErr on a success throws, because a success has no error to return.
    [Test]
    public void UnwrapErr_OnOk_Throws()
    {
        Assert.That(
            static () => Result.Ok().UnwrapErr(),
            Throws.InvalidOperationException.With.Message.EqualTo("The result is a success and has no error."));
    }

    // TryUnwrapErr hands out the error only on a failure.
    [Test]
    public void TryUnwrapErr_ForEitherState_HandsOutTheErrorOnErr()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Result.Ok().TryUnwrapErr(out _), Is.False);
            Assert.That(_failure.TryUnwrapErr(out var error), Is.True);
            Assert.That(error!.Message, Is.EqualTo("boom"));
        }
    }

    // And returns the other result after a success.
    [Test]
    public void And_OnOk_ReturnsTheOtherResult()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Result.Ok().And(Result.Ok(42)).Value, Is.EqualTo(42));
            Assert.That(Result.Ok().And(_failure).Error!.Message, Is.EqualTo("boom"));
        }
    }

    // And keeps the first failure.
    [Test]
    public void And_OnErr_KeepsTheFirstError()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(_failure.And(Result.Ok(42)).Error!.Message, Is.EqualTo("boom"));
            Assert.That(_failure.And(Result.Ok()).Error!.Message, Is.EqualTo("boom"));
        }
    }

    // ToString prints the state and, on a failure, the message.
    [Test]
    public void ToString_ForEitherState_PrintsTheStateAndTheMessage()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Result.Ok().ToString(), Is.EqualTo("Ok"));
            Assert.That(_failure.ToString(), Is.EqualTo("Err: boom"));
        }
    }
}
