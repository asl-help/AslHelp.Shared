using NUnit.Framework;
using System;
using System.Collections.Generic;

namespace AslHelp.Results.Tests;

public partial class ResultTests
{
    // Expect on a success returns without throwing.
    [Test]
    public void Expect_OnOk_DoesNotThrow()
    {
        Assert.That(static () => Result.Ok().Expect("unused"), Throws.Nothing);
    }

    // Expect on a failure throws with the caller's message and the error's message after it.
    [Test]
    public void Expect_OnErr_ThrowsWithTheGivenMessage()
    {
        Assert.That(
            static () => _failure.Expect("The level was not written"),
            Throws.InvalidOperationException.With.Message.EqualTo("The level was not written: boom"));
    }

    // Expect keeps the exception of an ExceptionError as the inner exception, like Unwrap.
    [Test]
    public void Expect_OnExceptionError_KeepsTheException()
    {
        InvalidOperationException exception = new("kaboom");
        Result result = ExceptionError.FromException(exception);

        Assert.That(
            () => result.Expect("The level was not written"),
            Throws.InvalidOperationException
                .With.Message.EqualTo("The level was not written: kaboom")
                .And.InnerException.SameAs(exception));
    }

    // ExpectErr returns the error of a failure.
    [Test]
    public void ExpectErr_OnErr_ReturnsTheError()
    {
        Assert.That(_failure.ExpectErr("unused").Message, Is.EqualTo("boom"));
    }

    // ExpectErr on a success throws with the caller's message.
    [Test]
    public void ExpectErr_OnOk_ThrowsWithTheGivenMessage()
    {
        Assert.That(
            static () => Result.Ok().ExpectErr("Expected a failure."),
            Throws.InvalidOperationException.With.Message.EqualTo("Expected a failure."));
    }

    // MapErr converts the error of a failure.
    [Test]
    public void MapErr_OnErr_ConvertsTheError()
    {
        var result = _failure.MapErr(static e => TestError.Failed($"wrapped {e.Message}"));

        Assert.That(result.Error!.Message, Is.EqualTo("wrapped boom"));
    }

    // MapErr keeps a success without calling the function.
    [Test]
    public void MapErr_OnOk_KeepsTheSuccess()
    {
        Assert.That(Result.Ok().MapErr(NotCalled.Function<ResultError, ResultError>).IsOk, Is.True);
    }

    // Match calls the success function on a success and the error function on a failure.
    [Test]
    public void Match_ForEitherState_CallsTheMatchingFunction()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Result.Ok().Match(static () => "ok", NotCalled.Function<ResultError, string>), Is.EqualTo("ok"));
            Assert.That(_failure.Match(NotCalled.Function<string>, static e => $"err {e.Message}"), Is.EqualTo("err boom"));
        }
    }

    // AndThen calls the continuation after a success.
    [Test]
    public void AndThen_OnOk_ReturnsTheContinuationsResult()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Result.Ok().AndThen(static () => Result.Ok(42)).Value, Is.EqualTo(42));
            Assert.That(Result.Ok().AndThen(static () => _failure).Error!.Message, Is.EqualTo("boom"));
        }
    }

    // AndThen keeps a failure without calling the continuation.
    [Test]
    public void AndThen_OnErr_KeepsTheError()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(_failure.AndThen(NotCalled.Function<Result<int>>).Error!.Message, Is.EqualTo("boom"));
            Assert.That(_failure.AndThen(NotCalled.Function<Result>).Error!.Message, Is.EqualTo("boom"));
        }
    }

    // Or keeps a success and returns the other result after a failure.
    [Test]
    public void Or_ForEitherState_ReplacesOnlyAFailure()
    {
        Result other = TestError.Failed("other");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(Result.Ok().Or(_failure).IsOk, Is.True);
            Assert.That(_failure.Or(Result.Ok()).IsOk, Is.True);
            Assert.That(_failure.Or(other).Error!.Message, Is.EqualTo("other"));
        }
    }

    // OrElse calls the recovery with the error of a failure.
    [Test]
    public void OrElse_OnErr_ReturnsTheRecoverysResult()
    {
        var result = _failure.OrElse(static e => TestError.Failed($"wrapped {e.Message}"));

        Assert.That(result.Error!.Message, Is.EqualTo("wrapped boom"));
    }

    // OrElse keeps a success without calling the recovery.
    [Test]
    public void OrElse_OnOk_KeepsTheSuccess()
    {
        Assert.That(Result.Ok().OrElse(NotCalled.Function<ResultError, Result>).IsOk, Is.True);
    }

    // Inspect calls the action after a success and returns the same result.
    [Test]
    public void Inspect_OnOk_CallsTheActionAndReturnsTheResult()
    {
        List<string> seen = [];
        var ok = Result.Ok();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(ok.Inspect(() => seen.Add("ok")), Is.EqualTo(ok));
            Assert.That(seen, Is.EqualTo(["ok"]));
        }
    }

    // Inspect skips the action on a failure.
    [Test]
    public void Inspect_OnErr_SkipsTheAction()
    {
        Assert.That(_failure.Inspect(NotCalled.Action), Is.EqualTo(_failure));
    }

    // InspectErr calls the action with the error of a failure and returns the same result.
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

    // InspectErr skips the action on a success.
    [Test]
    public void InspectErr_OnOk_SkipsTheAction()
    {
        var ok = Result.Ok();

        Assert.That(ok.InspectErr(NotCalled.Action), Is.EqualTo(ok));
    }

    // Every method checks its delegate or message before it reads the state, so null throws on a success and on a
    // failure alike.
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
        (string State, Result Result)[] results = [("Ok", Result.Ok()), ("Err", _failure)];

        foreach (var (state, result) in results)
        {
            yield return Call("Expect", state, "message", () => result.Expect(null!));
            yield return Call("ExpectErr", state, "message", () => result.ExpectErr(null!));
            yield return Call("MapErr", state, "selector", () => result.MapErr(null!));
            yield return Call("Match", state, "onOk", () => result.Match(null!, static _ => 0));
            yield return Call("Match", state, "onErr", () => result.Match(static () => 0, null!));
            yield return Call("AndThen", state, "continuation", () => result.AndThen(null!));
            yield return Call("AndThen<TResult>", state, "continuation", () => result.AndThen((Func<Result<int>>)null!));
            yield return Call("OrElse", state, "recovery", () => result.OrElse(null!));
            yield return Call("Inspect", state, "action", () => result.Inspect(null!));
            yield return Call("InspectErr", state, "action", () => result.InspectErr(null!));
        }
    }
}
