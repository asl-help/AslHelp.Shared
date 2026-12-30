using NUnit.Framework;
using System;

namespace AslHelp.Results.Tests;

[TestFixture]
public partial class ResultTests
{
    private static readonly Result _failure = TestError.Failed("boom");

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

    // Only an error makes a failure, so a default `Result` is a success.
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

    // The conversion throws for `null`, because a failure always has an error.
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

    // `Err` and `Ok` keep a failure and a success apart when the value is an error itself, which the conversion can't.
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

    [Test]
    public void Unwrap_OnOk_DoesNotThrow()
    {
        Assert.That(static () => Result.Ok().Unwrap(), Throws.Nothing);
    }

    [Test]
    public void Unwrap_OnErr_ThrowsWithTheErrorMessage()
    {
        Assert.That(static () => _failure.Unwrap(), Throws.InvalidOperationException.With.Message.EqualTo("boom"));
    }

    // The exception of an `ExceptionError` becomes the inner exception, so its stack trace isn't lost.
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

    [Test]
    public void UnwrapErr_OnErr_ReturnsTheError()
    {
        Assert.That(_failure.UnwrapErr().Message, Is.EqualTo("boom"));
    }

    [Test]
    public void UnwrapErr_OnOk_Throws()
    {
        Assert.That(
            static () => Result.Ok().UnwrapErr(),
            Throws.InvalidOperationException.With.Message.EqualTo("Cannot unwrap error on successful result."));
    }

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

    [Test]
    public void And_OnOk_ReturnsTheOtherResult()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Result.Ok().And(Result.Ok(42)).Value, Is.EqualTo(42));
            Assert.That(Result.Ok().And(_failure).Error!.Message, Is.EqualTo("boom"));
        }
    }

    [Test]
    public void And_OnErr_KeepsTheFirstError()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(_failure.And(Result.Ok(42)).Error!.Message, Is.EqualTo("boom"));
            Assert.That(_failure.And(Result.Ok()).Error!.Message, Is.EqualTo("boom"));
        }
    }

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
