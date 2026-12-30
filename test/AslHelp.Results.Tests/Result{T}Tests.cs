using NUnit.Framework;
using System;

namespace AslHelp.Results.Tests;

[TestFixture]
public partial class ResultOfTTests
{
    private static readonly Result<int> _failure = TestError.Failed("boom");

    [Test]
    public void Ok_WithNullValue_IsOkWithNull()
    {
        var result = Result.Ok<string?>(null);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.IsOk, Is.True);
            Assert.That(result.Value, Is.Null);
        }
    }

    // Only an error makes a failure, so a default `Result<T>` is a success.
    [Test]
    public void Default_Always_IsOkWithDefaultValue()
    {
        Result<int> result = default;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.IsOk, Is.True);
            Assert.That(result.Value, Is.Zero);
        }
    }

    [Test]
    public void ImplicitConversion_FromValue_IsOk()
    {
        Result<int> result = 42;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.IsOk, Is.True);
            Assert.That(result.Value, Is.EqualTo(42));
        }
    }

    [Test]
    public void ImplicitConversion_FromError_IsErrWithDefaultValue()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(_failure.IsErr, Is.True);
            Assert.That(_failure.Value, Is.Zero);
            Assert.That(_failure.Error!.Message, Is.EqualTo("boom"));
        }
    }

    // The conversion throws for `null`, because a failure always has an error.
    [Test]
    public void ImplicitConversion_FromNullError_Throws()
    {
        ResultError error = null!;

        Assert.That(() => (Result<int>)error, Throws.ArgumentNullException.With.Property(nameof(ArgumentNullException.ParamName)).EqualTo("error"));
    }

    // An exception isn't a `ResultError`, so it converts to a success like any other value.
    [Test]
    public void ImplicitConversion_FromException_IsOkWithTheExceptionAsValue()
    {
        InvalidOperationException exception = new("boom");
        Result<Exception> result = exception;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.IsOk, Is.True);
            Assert.That(result.Value, Is.SameAs(exception));
        }
    }

    [Test]
    public void Unwrap_OnOk_ReturnsTheValue()
    {
        Assert.That(Result.Ok(42).Unwrap(), Is.EqualTo(42));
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
        Result<int> result = ExceptionError.FromException(exception);

        Assert.That(
            result.Unwrap,
            Throws.InvalidOperationException
                .With.Message.EqualTo("kaboom")
                .And.InnerException.SameAs(exception));
    }

    [TestCaseSource(typeof(ExceptionErrorCases), nameof(ExceptionErrorCases.All))]
    public void Unwrap_OnAnyExceptionError_KeepsTheException(ExceptionError error)
    {
        Result<int> result = error;

        Assert.That(
            result.Unwrap,
            Throws.InvalidOperationException
                .With.Message.EqualTo(error.Message)
                .And.InnerException.SameAs(error.Exception));
    }

    [TestCaseSource(typeof(ExceptionErrorCases), nameof(ExceptionErrorCases.All))]
    public void Expect_OnAnyExceptionError_KeepsTheException(ExceptionError error)
    {
        Result<int> result = error;

        Assert.That(
            () => result.Expect("Reading"),
            Throws.InvalidOperationException
                .With.Message.EqualTo($"Reading: {error.Message}")
                .And.InnerException.SameAs(error.Exception));
    }

    [Test]
    public void UnwrapOr_ForEitherState_FallsBackOnlyOnErr()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Result.Ok(42).UnwrapOr(7), Is.EqualTo(42));
            Assert.That(_failure.UnwrapOr(7), Is.EqualTo(7));
        }
    }

    [Test]
    public void TryUnwrap_OnOk_HandsOutTheValue()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Result.Ok(42).TryUnwrap(out var value), Is.True);
            Assert.That(value, Is.EqualTo(42));
            Assert.That(Result.Ok(42).TryUnwrap(out var other, out var error), Is.True);
            Assert.That(other, Is.EqualTo(42));
            Assert.That(error, Is.Null);
        }
    }

    [Test]
    public void TryUnwrap_OnErr_HandsOutTheError()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(_failure.TryUnwrap(out _), Is.False);
            Assert.That(_failure.TryUnwrap(out _, out var error), Is.False);
            Assert.That(error!.Message, Is.EqualTo("boom"));
        }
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
            static () => Result.Ok(42).UnwrapErr(),
            Throws.InvalidOperationException.With.Message.EqualTo("Cannot unwrap error on successful result."));
    }

    [Test]
    public void TryUnwrapErr_ForEitherState_HandsOutTheErrorOnErr()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Result.Ok(42).TryUnwrapErr(out _), Is.False);
            Assert.That(_failure.TryUnwrapErr(out var error), Is.True);
            Assert.That(error!.Message, Is.EqualTo("boom"));
        }
    }

    [Test]
    public void Map_OnOk_ConvertsTheValue()
    {
        Assert.That(Result.Ok(42).Map(static v => v * 2).Value, Is.EqualTo(84));
    }

    // `Map` doesn't call the function on a failure.
    [Test]
    public void Map_OnErr_KeepsTheError()
    {
        Assert.That(_failure.Map(NotCalled.Function<int, string>).Error!.Message, Is.EqualTo("boom"));
    }

    [Test]
    public void And_OnOk_ReturnsTheOtherResult()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Result.Ok(42).And(Result.Ok("other")).Value, Is.EqualTo("other"));
            Assert.That(Result.Ok(42).And(Result.Ok()).IsOk, Is.True);
        }
    }

    [Test]
    public void And_OnErr_KeepsTheFirstError()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(_failure.And(Result.Ok("other")).Error!.Message, Is.EqualTo("boom"));
            Assert.That(_failure.And(Result.Ok()).Error!.Message, Is.EqualTo("boom"));
        }
    }

    [Test]
    public void ToString_ForEitherState_PrintsTheStateAndTheContent()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Result.Ok(42).ToString(), Is.EqualTo("Ok: 42"));
            Assert.That(_failure.ToString(), Is.EqualTo("Err: boom"));
        }
    }

    // `Result<T>` implements `IEquatable<Result<T>>`, so a comparison doesn't box it.
    [Test]
    public void Equals_ForEqualContent_IsTrue()
    {
        Result<int> ok = 42;
        Result<int> other = TestError.Failed("boom");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(ok, Is.InstanceOf<IEquatable<Result<int>>>());
            Assert.That(ok, Is.EqualTo(Result.Ok(42)));
            Assert.That(_failure, Is.EqualTo(other));
            Assert.That(ok, Is.Not.EqualTo(Result.Ok(43)));
            Assert.That(ok, Is.Not.EqualTo(_failure));
        }
    }
}
