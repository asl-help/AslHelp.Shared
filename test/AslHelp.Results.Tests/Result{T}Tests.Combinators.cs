using NUnit.Framework;
using System;
using System.Collections.Generic;

namespace AslHelp.Results.Tests;

public partial class ResultOfTTests
{
    [Test]
    public void Expect_OnOk_ReturnsTheValue()
    {
        Assert.That(Result.Ok(42).Expect("unused"), Is.EqualTo(42));
    }

    // The message of the error follows the message of the caller.
    [Test]
    public void Expect_OnErr_ThrowsWithTheGivenMessage()
    {
        Assert.That(
            static () => _failure.Expect("The level was not read"),
            Throws.InvalidOperationException.With.Message.EqualTo("The level was not read: boom"));
    }

    // The exception of an `ExceptionError` becomes the inner exception, as in `Unwrap`.
    [Test]
    public void Expect_OnExceptionError_KeepsTheException()
    {
        InvalidOperationException exception = new("kaboom");
        Result<int> result = ExceptionError.FromException(exception);

        Assert.That(
            () => result.Expect("The level was not read"),
            Throws.InvalidOperationException
                .With.Message.EqualTo("The level was not read: kaboom")
                .And.InnerException.SameAs(exception));
    }

    [Test]
    public void UnwrapOrDefault_ForEitherState_FallsBackOnlyOnErr()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Result.Ok(42).UnwrapOrDefault(), Is.EqualTo(42));
            Assert.That(_failure.UnwrapOrDefault(), Is.Zero);
        }
    }

    // `UnwrapOrElse` doesn't call the function on a success.
    [Test]
    public void UnwrapOrElse_OnOk_ReturnsTheValue()
    {
        Assert.That(Result.Ok(42).UnwrapOrElse(NotCalled.Function<ResultError, int>), Is.EqualTo(42));
    }

    [Test]
    public void UnwrapOrElse_OnErr_ConvertsTheError()
    {
        Assert.That(_failure.UnwrapOrElse(static e => e.Message.Length), Is.EqualTo(4));
    }

    [Test]
    public void ExpectErr_OnErr_ReturnsTheError()
    {
        Assert.That(_failure.ExpectErr("unused").Message, Is.EqualTo("boom"));
    }

    // The value follows the message of the caller.
    [Test]
    public void ExpectErr_OnOk_ThrowsWithTheGivenMessage()
    {
        Assert.That(
            static () => Result.Ok(42).ExpectErr("The level was read"),
            Throws.InvalidOperationException.With.Message.EqualTo("The level was read: 42"));
    }

    // A function can return errors of different types.
    [Test]
    public void MapErr_OnErr_ConvertsTheError()
    {
        var result = _failure.MapErr(static e => e.Message.Length > 0
            ? TestError.Failed("long")
            : ExceptionError.FromException(new InvalidOperationException("short")));

        Assert.That(result.Error!.Message, Is.EqualTo("long"));
    }

    // `MapErr` doesn't call the function on a success.
    [Test]
    public void MapErr_OnOk_KeepsTheValue()
    {
        Assert.That(Result.Ok(42).MapErr(NotCalled.Function<ResultError, ResultError>).Value, Is.EqualTo(42));
    }

    [Test]
    public void MapOr_ForEitherState_FallsBackOnlyOnErr()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Result.Ok(42).MapOr(0, static v => v * 2), Is.EqualTo(84));
            Assert.That(_failure.MapOr(0, NotCalled.Function<int, int>), Is.Zero);
        }
    }

    [Test]
    public void Match_ForEitherState_CallsTheMatchingFunction()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Result.Ok(42).Match(static v => $"ok {v}", NotCalled.Function<ResultError, string>), Is.EqualTo("ok 42"));
            Assert.That(_failure.Match(NotCalled.Function<int, string>, static e => $"err {e.Message}"), Is.EqualTo("err boom"));
        }
    }

    [Test]
    public void AndThen_OnOk_ReturnsTheContinuationsResult()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Result.Ok(42).AndThen(static v => Result.Ok($"value {v}")).Value, Is.EqualTo("value 42"));
            Assert.That(Result.Ok(42).AndThen(static _ => Result.Ok()).IsOk, Is.True);
        }
    }

    // `AndThen` doesn't call the continuation on a failure.
    [Test]
    public void AndThen_OnErr_KeepsTheError()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(_failure.AndThen(NotCalled.Function<int, Result<string>>).Error!.Message, Is.EqualTo("boom"));
            Assert.That(_failure.AndThen(NotCalled.Function<int, Result>).Error!.Message, Is.EqualTo("boom"));
        }
    }

    [Test]
    public void Or_ForEitherState_ReplacesOnlyAFailure()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Result.Ok(42).Or(Result.Ok(7)).Value, Is.EqualTo(42));
            Assert.That(_failure.Or(Result.Ok(7)).Value, Is.EqualTo(7));
        }
    }

    [Test]
    public void OrElse_OnErr_ReturnsTheRecoverysResult()
    {
        Assert.That(_failure.OrElse(static e => Result.Ok(e.Message.Length)).Value, Is.EqualTo(4));
    }

    // `OrElse` doesn't call the recovery on a success.
    [Test]
    public void OrElse_OnOk_KeepsTheValue()
    {
        Assert.That(Result.Ok(42).OrElse(NotCalled.Function<ResultError, Result<int>>).Value, Is.EqualTo(42));
    }

    [Test]
    public void Inspect_OnOk_CallsTheActionAndReturnsTheResult()
    {
        List<int> seen = [];
        var ok = Result.Ok(42);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(ok.Inspect(seen.Add), Is.EqualTo(ok));
            Assert.That(seen, Is.EqualTo([42]));
        }
    }

    [Test]
    public void Inspect_OnErr_SkipsTheAction()
    {
        Assert.That(_failure.Inspect(NotCalled.Action), Is.EqualTo(_failure));
    }

    [Test]
    public void InspectErr_OnErr_CallsTheActionAndReturnsTheResult()
    {
        List<string> seen = [];

        using (Assert.EnterMultipleScope())
        {
            Assert.That(_failure.InspectErr(e => seen.Add(e.Message)), Is.EqualTo(_failure));
            Assert.That(seen, Is.EqualTo(["boom"]));
        }
    }

    [Test]
    public void InspectErr_OnOk_SkipsTheAction()
    {
        var ok = Result.Ok(42);

        Assert.That(ok.InspectErr(NotCalled.Action), Is.EqualTo(ok));
    }

    // Each method checks its argument before it reads the state, so `null` throws on a success too.
    [TestCaseSource(nameof(NullArgumentCalls))]
    public void Method_WithNullArgument_ThrowsOnEitherState(Action call, string paramName)
    {
        Assert.That(() => call(), Throws.ArgumentNullException.With.Property(nameof(ArgumentNullException.ParamName)).EqualTo(paramName));
    }

    private static TestCaseData Call(string method, string state, string paramName, Action call)
    {
        return new TestCaseData(call, paramName).SetArgDisplayNames(method, state);
    }

    private static IEnumerable<TestCaseData> NullArgumentCalls()
    {
        (string State, Result<int> Result)[] results = [("Ok", Result.Ok(42)), ("Err", _failure)];

        foreach (var (state, result) in results)
        {
            yield return Call("Expect", state, "message", () => result.Expect(null!));
            yield return Call("UnwrapOrElse", state, "errorSelector", () => result.UnwrapOrElse(null!));
            yield return Call("ExpectErr", state, "message", () => result.ExpectErr(null!));
            yield return Call("Map", state, "selector", () => result.Map<string>(null!));
            yield return Call("MapErr", state, "selector", () => result.MapErr(null!));
            yield return Call("MapOr", state, "selector", () => result.MapOr(0, null!));
            yield return Call("Match", state, "onOk", () => result.Match(null!, static _ => 0));
            yield return Call("Match", state, "onErr", () => result.Match(static v => v, null!));
            yield return Call("AndThen", state, "continuation", () => result.AndThen(null!));
            yield return Call("AndThen<TResult>", state, "continuation", () => result.AndThen((Func<int, Result<string>>)null!));
            yield return Call("OrElse", state, "recovery", () => result.OrElse(null!));
            yield return Call("Inspect", state, "action", () => result.Inspect(null!));
            yield return Call("InspectErr", state, "action", () => result.InspectErr(null!));
        }
    }
}
