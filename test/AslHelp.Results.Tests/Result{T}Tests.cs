using NUnit.Framework;
using System;

namespace AslHelp.Results.Tests;

[TestFixture]
public partial class ResultOfTTests
{
    private static readonly Result<int> _failure = TestError.Failed("boom");

    // A success may have a null value where the type allows one.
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

    // A default Result<T> is a success whose value is the type's default.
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

    // A value converts to a success on its own.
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

    // An error converts to a failure whose value is the type's default.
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

    // The implicit conversion refuses a null error instead of building a failure that reports nothing.
    [Test]
    public void ImplicitConversion_FromNullError_Throws()
    {
        ResultError error = null!;

        Assert.That(() => (Result<int>)error, Throws.ArgumentNullException.With.Property(nameof(ArgumentNullException.ParamName)).EqualTo("error"));
    }

    // An exception is a value like any other, so Result<Exception> is a success with the exception as its value.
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

    // Unwrap returns the value of a success.
    [Test]
    public void Unwrap_OnOk_ReturnsTheValue()
    {
        Assert.That(Result.Ok(42).Unwrap(), Is.EqualTo(42));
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

    // UnwrapOr returns the value of a success and the fallback on a failure.
    [Test]
    public void UnwrapOr_ForEitherState_FallsBackOnlyOnErr()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Result.Ok(42).UnwrapOr(7), Is.EqualTo(42));
            Assert.That(_failure.UnwrapOr(7), Is.EqualTo(7));
        }
    }

    // TryUnwrap hands out the value of a success.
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

    // TryUnwrap hands out the error of a failure.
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
            static () => Result.Ok(42).UnwrapErr(),
            Throws.InvalidOperationException.With.Message.EqualTo("The result is a success and has no error."));
    }

    // TryUnwrapErr hands out the error only on a failure.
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

    // Map converts the value of a success.
    [Test]
    public void Map_OnOk_ConvertsTheValue()
    {
        Assert.That(Result.Ok(42).Map(static v => v * 2).Value, Is.EqualTo(84));
    }

    // Map keeps a failure without calling the function.
    [Test]
    public void Map_OnErr_KeepsTheError()
    {
        Assert.That(_failure.Map(NotCalled.Function<int, string>).Error!.Message, Is.EqualTo("boom"));
    }

    // And returns the other result after a success.
    [Test]
    public void And_OnOk_ReturnsTheOtherResult()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Result.Ok(42).And(Result.Ok("other")).Value, Is.EqualTo("other"));
            Assert.That(Result.Ok(42).And(Result.Ok()).IsOk, Is.True);
        }
    }

    // And keeps the first failure.
    [Test]
    public void And_OnErr_KeepsTheFirstError()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(_failure.And(Result.Ok("other")).Error!.Message, Is.EqualTo("boom"));
            Assert.That(_failure.And(Result.Ok()).Error!.Message, Is.EqualTo("boom"));
        }
    }

    // ToString prints the state with the value or the message.
    [Test]
    public void ToString_ForEitherState_PrintsTheStateAndTheContent()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Result.Ok(42).ToString(), Is.EqualTo("Ok: 42"));
            Assert.That(_failure.ToString(), Is.EqualTo("Err: boom"));
        }
    }

    // Results are equal when their values or their errors are equal, through IEquatable so nothing boxes.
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
