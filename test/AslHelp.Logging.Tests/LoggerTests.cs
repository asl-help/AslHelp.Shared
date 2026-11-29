using NUnit.Framework;
using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace AslHelp.Logging.Tests;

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

    // A disposed logger would never dispose a sink added to it, so the caller keeps it.
    [Test]
    public void AddSink_AfterDispose_Throws()
    {
        Logger logger = new();
        logger.Dispose();

        using RecordingSink sink = new(LogLevel.Trace);

        Assert.That(() => logger.AddSink(sink), Throws.InstanceOf<ObjectDisposedException>());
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

    // A script disposes its scopes by hand, so it can dispose the outer one first, which closes the inner one with it.
    [Test]
    public void BeginScope_OuterDisposedBeforeInner_LeavesNoIndent()
    {
        using Logger logger = new();
        RecordingSink sink = new(LogLevel.Trace);
        logger.AddSink(sink);

        var outer = logger.BeginScope();
        var inner = logger.BeginScope();

        outer.Dispose();
        logger.Log(Event(LogLevel.Information, "after outer"));

        inner.Dispose();
        logger.Log(Event(LogLevel.Information, "after inner"));

        int[] depths = [0, 0];

        Assert.That(sink.Events.Select(static e => e.Indent), Is.EqualTo(depths));
    }

    // Disposing an inner scope after its outer one doesn't close a scope that was opened after the outer one.
    [Test]
    public void BeginScope_InnerDisposedAfterItsOuter_KeepsALaterScopeOpen()
    {
        using Logger logger = new();
        RecordingSink sink = new(LogLevel.Trace);
        logger.AddSink(sink);

        var outer = logger.BeginScope();
        var inner = logger.BeginScope();
        outer.Dispose();

        using (logger.BeginScope())
        {
            inner.Dispose();
            logger.Log(Event(LogLevel.Information, "later"));
        }

        Assert.That(sink.Events.Single().Indent, Is.EqualTo(1));
    }

    // A stale inner scope doesn't close the newer scopes, even when they reach as deep as it did.
    [Test]
    public void BeginScope_InnerDisposedAfterNewerScopes_KeepsThemOpen()
    {
        using Logger logger = new();
        RecordingSink sink = new(LogLevel.Trace);
        logger.AddSink(sink);

        var outer = logger.BeginScope();
        var inner = logger.BeginScope();
        outer.Dispose();

        using (logger.BeginScope())
        using (logger.BeginScope())
        {
            inner.Dispose();
            logger.Log(Event(LogLevel.Information, "later"));
        }

        Assert.That(sink.Events.Single().Indent, Is.EqualTo(2));
    }

    // Disposing a scope on another flow only closes it there, so the flow that opened it can still close it.
    [Test]
    public async Task BeginScope_DisposedOnAnotherFlowFirst_ClosesOnItsOwnFlow()
    {
        using Logger logger = new();
        RecordingSink sink = new(LogLevel.Trace);
        logger.AddSink(sink);

        var scope = logger.BeginScope();
        await Task.Run(scope.Dispose);

        scope.Dispose();
        logger.Log(Event(LogLevel.Information, "after"));

        Assert.That(sink.Events.Single().Indent, Is.Zero);
    }

    // Work started inside a scope starts at the depth of the scope.
    [Test]
    public async Task Log_InATaskStartedInsideAScope_IsIndented()
    {
        using Logger logger = new();
        RecordingSink sink = new(LogLevel.Trace);
        logger.AddSink(sink);

        using (logger.BeginScope())
        {
            await Task.Run(() => logger.Log(Event(LogLevel.Information, "task")));
        }

        Assert.That(sink.Events.Single().Indent, Is.EqualTo(1));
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

    [Test]
    public void Log_AnInterpolationBelowASinksMinimum_NeverReachesIt()
    {
        using Logger logger = new();
        RecordingSink sink = new(LogLevel.Warning);
        logger.AddSink(sink);

        logger.Log(LogLevel.Information, $"chatter");
        logger.Log(LogLevel.Warning, $"worth knowing");

        string[] expected = ["worth knowing"];

        Assert.That(sink.Events.Select(static e => e.Message), Is.EqualTo(expected));
    }

    [Test]
    public void Log_ASinkTakingEverything_HasTheMemberFileAndLine()
    {
        using Logger logger = new();
        RecordingSink sink = new(LogLevel.Trace);
        logger.AddSink(sink);

        logger.Log(LogLevel.Information, $"here");

        var e = sink.Events.Single();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(e.MemberName, Is.EqualTo(nameof(Log_ASinkTakingEverything_HasTheMemberFileAndLine)));
            Assert.That(e.FilePath, Does.EndWith("LoggerTests.cs"));
            Assert.That(e.LineNumber, Is.GreaterThan(0));
        }
    }

    [Test]
    public void Log_AnInterpolationWithNoSinkThatWould_BuildsNothing()
    {
        using Logger logger = new();
        logger.AddSink(new RecordingSink(LogLevel.Information));

        Counted value = new();
        logger.Log(LogLevel.Trace, $"read {value}");

        Assert.That(value.Renders, Is.Zero);
    }

    [Test]
    public void Log_AnInterpolationWithASinkThatWould_BuildsTheMessage()
    {
        using Logger logger = new();
        RecordingSink sink = new(LogLevel.Trace);
        logger.AddSink(sink);

        Counted value = new();
        logger.Log(LogLevel.Trace, $"read {value}");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(value.Renders, Is.EqualTo(1));
            Assert.That(sink.Events[0].Message, Is.EqualTo("read counted"));
        }
    }

    [Test]
    public void Log_AnAddress_RendersItInHex()
    {
        using Logger logger = new();
        RecordingSink sink = new(LogLevel.Trace);
        logger.AddSink(sink);

        nint address = unchecked((nint)0x7FF612345678L);
        nuint unsigned = unchecked((nuint)0x7FF612345678UL);

        logger.Log(LogLevel.Trace, $"at 0x{address:X} and 0x{unsigned:X}");

        // nint isn't IFormattable on .NET Framework 4.8.1, where the generic overload would render it in decimal.
        Assert.That(sink.Events.Single().Message, Is.EqualTo("at 0x7FF612345678 and 0x7FF612345678"));
    }

    [Test]
    public void Log_ANegativeAddressWithADecimalFormat_RendersItsSign()
    {
        using Logger logger = new();
        RecordingSink sink = new(LogLevel.Trace);
        logger.AddSink(sink);

        nint negative = -16;
        logger.Log(LogLevel.Trace, $"{negative:D} [{negative,5:D}] {(nint)(-1000):N0} {negative}");

        Assert.That(sink.Events.Single().Message, Is.EqualTo("-16 [  -16] -1,000 -16"));
    }

#if NET
    // An address appends through an overload of its own, so it costs no more than a long.
    [Test]
    public void Log_AnAddressWithoutAFormat_AllocatesAsMuchAsALong()
    {
        using Logger logger = new();
        logger.AddSink(new RecordingSink(LogLevel.Trace));

        nint address = unchecked((nint)0x7FF612345678L);
        long number = 0x7FF612345678;

        // The first lines warm up the cached builder and the list of events.
        logger.Log(LogLevel.Trace, $"{address}");
        logger.Log(LogLevel.Trace, $"{number}");

        long before = GC.GetAllocatedBytesForCurrentThread();
        logger.Log(LogLevel.Trace, $"{address}");
        long forAddress = GC.GetAllocatedBytesForCurrentThread() - before;

        before = GC.GetAllocatedBytesForCurrentThread();
        logger.Log(LogLevel.Trace, $"{number}");
        long forNumber = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.That(forAddress, Is.EqualTo(forNumber));
    }
#endif

    // A line reads the same on every machine, so a decimal separator never follows the culture of the thread.

    [Test]
    [SetCulture("de-DE")]
    public void Log_ANumberUnderACultureWithADecimalComma_WritesADecimalPoint()
    {
        using Logger logger = new();
        RecordingSink sink = new(LogLevel.Trace);
        logger.AddSink(sink);

        double ratio = 1.5;
        decimal price = 2.25m;
        logger.Log(LogLevel.Information, $"{ratio} {ratio:F2} {price}");

        Assert.That(sink.Events.Single().Message, Is.EqualTo("1.5 1.50 2.25"));
    }

    [Test]
    public void Log_ValuesWithAFormat_RendersEachWithItsFormat()
    {
        using Logger logger = new();
        RecordingSink sink = new(LogLevel.Trace);
        logger.AddSink(sink);

        int small = 255;
        long large = 0x1_0000_0000L;
        uint count = 7;
        ulong mask = 0xF0;
        float half = 0.5f;
        logger.Log(LogLevel.Information, $"{small:X} {large:X} {count:D3} {mask:X4} {half:F1} {small}");

        Assert.That(sink.Events.Single().Message, Is.EqualTo("FF 100000000 007 00F0 0.5 255"));
    }

    [Test]
    public void Log_ValuesWithAnAlignment_PadsEachToItsWidth()
    {
        using Logger logger = new();
        RecordingSink sink = new(LogLevel.Trace);
        logger.AddSink(sink);

        string name = "hp";
        int value = 255;
        nint address = 0x10;
        var time = TimeSpan.FromSeconds(1);
        logger.Log(LogLevel.Information, $"[{name,-4}] [{value,6:X}] [{true,-6}] [{"ab".AsSpan(),3}] [{address,4:X}] [{time,10:c}] [{value,1}]");

        Assert.That(sink.Events.Single().Message, Is.EqualTo("[hp  ] [    FF] [True  ] [ ab] [  10] [  00:00:01] [255]"));
    }

    [Test]
    public void Log_AStringASpanAndABool_WritesThemAsTheyAre()
    {
        using Logger logger = new();
        RecordingSink sink = new(LogLevel.Trace);
        logger.AddSink(sink);

        string? missing = null;
        logger.Log(LogLevel.Information, $"{"name"} {"abcd".AsSpan(1, 2)} {true} [{missing}]");

        Assert.That(sink.Events.Single().Message, Is.EqualTo("name bc True []"));
    }

    // A value that writes a line of its own while it's formatted gets a builder of its own, so neither line mixes in

    // the other.

    [Test]
    public void Log_AValueThatLogsWhileItIsFormatted_KeepsBothMessagesApart()
    {
        using Logger logger = new();
        RecordingSink sink = new(LogLevel.Trace);
        logger.AddSink(sink);

        Nested value = new(logger);
        logger.Log(LogLevel.Information, $"outer {value} end");
        logger.Log(LogLevel.Information, $"again");

        Assert.That(sink.Events.Select(static e => e.Message), Is.EqualTo(["inner", "outer nested end", "again"]));
    }

    [Test]
    public void Log_AStringBelowEveryMinimum_NeverReachesASink()
    {
        using Logger logger = new();
        RecordingSink sink = new(LogLevel.Warning);
        logger.AddSink(sink);

        string message = "chatter";
        logger.Log(LogLevel.Information, message);

        Assert.That(sink.Events, Is.Empty);
    }

    [Test]
    public void BeginScope_NestedHeaders_IndentTheLinesUnderEach()
    {
        using Logger logger = new();
        RecordingSink sink = new(LogLevel.Trace);
        logger.AddSink(sink);

        using (logger.BeginScope(LogLevel.Information, "Attaching to game"))
        using (logger.BeginScope(LogLevel.Information, "Reading modules"))
        {
            logger.Log(LogLevel.Information, $"count: {12}");
        }

        logger.Log(LogLevel.Information, $"Attached");

        var format = LogFormatter.Create(LogLevel.Debug, includeTimestamp: false);
        string[] expected = ["[info] Attaching to game", "[info]   => Reading modules", "[info]     => count: 12", "[info] Attached"];

        Assert.That(sink.Events.Select(e => format(in e)), Is.EqualTo(expected));
    }

    [Test]
    public void BeginScope_AnInterpolatedHeaderNoSinkWrites_BuildsNothing()
    {
        using Logger logger = new();
        RecordingSink sink = new(LogLevel.Information);
        logger.AddSink(sink);

        Counted value = new();

        using (logger.BeginScope(LogLevel.Trace, $"Reading {value}"))
        {
            logger.Log(LogLevel.Information, $"inside");
        }

        using (Assert.EnterMultipleScope())
        {
            Assert.That(value.Renders, Is.Zero);
            Assert.That(sink.Events.Single().Indent, Is.Zero);
        }
    }

    [Test]
    public void BeginScope_AnInterpolatedHeaderASinkWrites_WritesItAndIndents()
    {
        using Logger logger = new();
        RecordingSink sink = new(LogLevel.Trace);
        logger.AddSink(sink);

        int count = 12;

        using (logger.BeginScope(LogLevel.Debug, $"Reading {count} modules"))
        {
            logger.Log(LogLevel.Debug, $"inside");
        }

        Assert.That(sink.Events.Select(static e => (e.Message, e.Indent)), Is.EqualTo([("Reading 12 modules", 0), ("inside", 1)]));
    }

    // A header that no sink writes opens no scope, so the lines under it aren't indented under a missing line.

    [Test]
    public void BeginScope_WithAHeaderNoSinkWrites_IndentsNothing()
    {
        using Logger logger = new();
        RecordingSink sink = new(LogLevel.Warning);
        logger.AddSink(sink);

        using (logger.BeginScope(LogLevel.Debug, "a header no sink writes"))
        {
            logger.Log(LogLevel.Warning, $"careful");
        }

        Assert.That(sink.Events.Single().Indent, Is.Zero);
    }

    [Test]
    public void Log_WithAStringThatAlreadyExists_WritesIt()
    {
        using Logger logger = new();
        RecordingSink sink = new(LogLevel.Trace);
        logger.AddSink(sink);

        string message = "already a string";
        logger.Log(LogLevel.Debug, message);

        Assert.That(sink.Events.Single().Message, Is.EqualTo(message));
    }

    // A script calls through `dynamic`, which only binds members of the type.
    [Test]
    public void Log_ThroughDynamic_WritesTheMessage()
    {
        using Logger logger = new();
        RecordingSink sink = new(LogLevel.Trace);
        logger.AddSink(sink);

        dynamic script = logger;
        script.Log(LogLevel.Information, "from a script");

        var e = sink.Events.Single();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(e.Level, Is.EqualTo(LogLevel.Information));
            Assert.That(e.Message, Is.EqualTo("from a script"));
            Assert.That(e.MemberName, Is.Empty);
            Assert.That(e.FilePath, Is.Empty);
            Assert.That(e.LineNumber, Is.Zero);
        }
    }

    [Test]
    public void BeginScope_ThroughDynamic_WritesTheHeaderAndIndents()
    {
        using Logger logger = new();
        RecordingSink sink = new(LogLevel.Trace);
        logger.AddSink(sink);

        dynamic script = logger;

        using (script.BeginScope(LogLevel.Debug, "header"))
        {
            logger.Log(LogLevel.Debug, "inside");
        }

        var header = sink.Events[0];

        using (Assert.EnterMultipleScope())
        {
            Assert.That(sink.Events.Select(static e => (e.Message, e.Indent)), Is.EqualTo([("header", 0), ("inside", 1)]));
            Assert.That(header.Level, Is.EqualTo(LogLevel.Debug));
            Assert.That(header.MemberName, Is.Empty);
            Assert.That(header.FilePath, Is.Empty);
            Assert.That(header.LineNumber, Is.Zero);
        }
    }

    // A script passes a variable through `dynamic`, where the compiler doesn't warn about null.
    [Test]
    public void Log_ANullMessageThroughDynamic_WritesAnEmptyMessage()
    {
        using Logger logger = new();
        RecordingSink sink = new(LogLevel.Trace);
        logger.AddSink(sink);

        dynamic script = logger;
        string? message = null;

        script.Log(LogLevel.Information, message);

        using (script.BeginScope(LogLevel.Information, message))
        {
        }

        Assert.That(sink.Events.Select(static e => e.Message), Is.EqualTo(["", ""]));
    }

    private static LogEvent Event(LogLevel level, string message)
    {
        return new(level, message, "", "", 0);
    }
}
