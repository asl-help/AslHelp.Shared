using AslHelp.Logging;
using NUnit.Framework;
using System;
using System.Linq;
using System.Threading;

namespace AslHelp.Tests.Logging;

[TestFixture]
public partial class LoggerTests
{
    [Test]
    public void Log_BelowASinksMinimum_NeverReachesIt()
    {
        using Logger logger = new();
        RecordingSink sink = new(LogLevel.Warning);
        logger.AddSink(sink);

        logger.Log(Event(LogLevel.Information, "chatter"));
        logger.Log(Event(LogLevel.Warning, "worth knowing"));

        string[] expected = ["worth knowing"];

        Assert.That(sink.Events.Select(static e => e.Message), Is.EqualTo(expected));
    }

    [Test]
    public void Log_SinksAtDifferentLevels_EachGetsItsOwnShare()
    {
        using Logger logger = new();
        RecordingSink quiet = new(LogLevel.Error);
        RecordingSink verbose = new(LogLevel.Trace);
        logger.AddSink(quiet);
        logger.AddSink(verbose);

        logger.Log(Event(LogLevel.Debug, "detail"));
        logger.Log(Event(LogLevel.Error, "broken"));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(quiet.Events, Has.Count.EqualTo(1));
            Assert.That(verbose.Events, Has.Count.EqualTo(2));
        }
    }

    [Test]
    public void IsEnabled_WithNoSinkThatWould_IsFalse()
    {
        using Logger logger = new();

        Assert.That(logger.IsEnabled(LogLevel.Error), Is.False);
    }

    [Test]
    public void IsEnabled_WithASinkTurnedOff_IsFalse()
    {
        using Logger logger = new();
        logger.AddSink(new RecordingSink(LogLevel.Off));

        Assert.That(logger.IsEnabled(LogLevel.Error), Is.False);
    }

    [Test]
    public void IsEnabled_SinksAtDifferentLevels_TakesTheLowestAnyOfThemAccepts()
    {
        using Logger logger = new();
        logger.AddSink(new RecordingSink(LogLevel.Error));
        logger.AddSink(new RecordingSink(LogLevel.Debug));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(logger.IsEnabled(LogLevel.Debug), Is.True);
            Assert.That(logger.IsEnabled(LogLevel.Trace), Is.False);
        }
    }

    [Test]
    public void Dispose_ASinkStillAttached_DisposesItAndStopsWriting()
    {
        Logger logger = new();
        RecordingSink sink = new(LogLevel.Trace);
        logger.AddSink(sink);

        logger.Dispose();
        logger.Log(Event(LogLevel.Error, "after"));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(sink.IsDisposed, Is.True);
            Assert.That(sink.Events, Is.Empty);
        }
    }

    // The logger reads the level of a sink when the sink is added, not once for every line.
    [Test]
    public void Log_ToASinkWhoseLevelChangesAfterItWasAdded_KeepsTheLevelItWasAddedWith()
    {
        using Logger logger = new();
        ChangingLevelSink sink = new(LogLevel.Warning);
        logger.AddSink(sink);
        logger.AddSink(new RecordingSink(LogLevel.Trace));

        sink.Level = LogLevel.Trace;
        logger.Log(Event(LogLevel.Information, "chatter"));
        logger.Log(Event(LogLevel.Warning, "worth knowing"));

        Assert.That(sink.Messages, Is.EqualTo(["worth knowing"]));
    }

    [Test]
    public void AddSink_WithNoSink_ThrowsForTheArgument()
    {
        using Logger logger = new();

        Assert.That(() => logger.AddSink(null!), Throws.ArgumentNullException);
    }

    // A sink that throws while it's disposed doesn't keep the sinks after it open.
    [Test]
    public void Dispose_ASinkThatThrows_StillDisposesTheOthersAndThrowsAfterwards()
    {
        Logger logger = new();
        RecordingSink first = new(LogLevel.Trace);
        RecordingSink last = new(LogLevel.Trace);
        logger.AddSink(first);
        logger.AddSink(new ThrowingSink());
        logger.AddSink(last);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(logger.Dispose, Throws.TypeOf<AggregateException>().With.InnerException.TypeOf<InvalidOperationException>());
            Assert.That(first.IsDisposed, Is.True);
            Assert.That(last.IsDisposed, Is.True);
            Assert.That(logger.Dispose, Throws.Nothing);
        }
    }

    // Writing takes no lock, so a sink that writes a line or adds a sink while it writes doesn't deadlock or throw.
    [Test]
    public void Log_ASinkThatWritesAndAddsASinkWhileItWrites_Works()
    {
        using Logger logger = new();
        RecordingSink added = new(LogLevel.Trace);
        ReentrantSink sink = new(logger, added);
        logger.AddSink(sink);

        logger.Log(Event(LogLevel.Information, "outer"));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(sink.Messages, Is.EqualTo(["outer", "inner"]));
            Assert.That(added.Events.Select(static e => e.Message), Is.EqualTo(["inner"]));
        }
    }

    [Test]
    public void BeginScope_NestedScopes_IndentEachLineByItsDepth()
    {
        using Logger logger = new();
        RecordingSink sink = new(LogLevel.Trace);
        logger.AddSink(sink);

        logger.Log(Event(LogLevel.Information, "outer"));

        using (logger.BeginScope())
        {
            logger.Log(Event(LogLevel.Information, "inner"));

            using (logger.BeginScope())
            {
                logger.Log(Event(LogLevel.Information, "deeper"));
            }

            logger.Log(Event(LogLevel.Information, "inner again"));
        }

        logger.Log(Event(LogLevel.Information, "after"));

        int[] depths = [0, 1, 2, 1, 0];

        Assert.That(sink.Events.Select(static e => e.Indent), Is.EqualTo(depths));
    }

    // A scope closes once, so disposing it again doesn't take the depth of the scope around it.
    [Test]
    public void BeginScope_DisposedTwice_KeepsTheOuterDepth()
    {
        using Logger logger = new();
        RecordingSink sink = new(LogLevel.Trace);
        logger.AddSink(sink);

        using (logger.BeginScope())
        {
            var inner = logger.BeginScope();
            inner.Dispose();
            inner.Dispose();

            logger.Log(Event(LogLevel.Information, "outer"));
        }

        logger.Log(Event(LogLevel.Information, "after"));

        int[] depths = [1, 0];

        Assert.That(sink.Events.Select(static e => e.Indent), Is.EqualTo(depths));
    }

    // A sink that formats later reads the depth from the event, so closing the scope first doesn't change the line.
    [Test]
    public void Log_InsideAScope_KeepsTheDepthInTheEvent()
    {
        using Logger logger = new();
        RecordingSink sink = new(LogLevel.Trace);
        logger.AddSink(sink);

        using (logger.BeginScope())
        {
            logger.Log(Event(LogLevel.Information, "inner"));
        }

        var logEvent = sink.Events.Single();

        Assert.That(LogFormatter.Create(LogLevel.Debug, includeTimestamp: false)(in logEvent), Is.EqualTo("[info]   => inner"));
    }

    // The depth belongs to the async flow, so a line another thread writes while a scope is open isn't indented.
    [Test]
    public void Log_OnAnotherThreadWhileAScopeIsOpen_IsNotIndented()
    {
        using Logger logger = new();
        RecordingSink sink = new(LogLevel.Trace);
        logger.AddSink(sink);

        using ManualResetEventSlim opened = new();
        using ManualResetEventSlim logged = new();

        Thread other = new(() =>
        {
            opened.Wait();
            logger.Log(Event(LogLevel.Information, "other"));
            logged.Set();
        });

        other.Start();

        using (logger.BeginScope())
        {
            opened.Set();
            logged.Wait();
        }

        other.Join();

        Assert.That(sink.Events.Single().Indent, Is.Zero);
    }

    // The logger adds its depth to the indent an event already has.
    [Test]
    public void Log_AnIndentedEventInsideAScope_AddsTheDepth()
    {
        using Logger logger = new();
        RecordingSink sink = new(LogLevel.Trace);
        logger.AddSink(sink);

        using (logger.BeginScope())
        {
            logger.Log(Event(LogLevel.Information, "relayed") with { Indent = 2 });
        }

        Assert.That(sink.Events.Single().Indent, Is.EqualTo(3));
    }

    private static LogEvent Event(LogLevel level, string message)
    {
        return new(level, message, "", "", 0);
    }
}
