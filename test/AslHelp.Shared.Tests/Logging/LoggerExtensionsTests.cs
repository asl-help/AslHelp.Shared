using AslHelp.Logging;
using NUnit.Framework;
using System;
using System.Linq;

namespace AslHelp.Tests.Logging;

[TestFixture]
public partial class LoggerExtensionsTests
{
    [Test]
    public void Log_BelowASinksMinimum_NeverReachesIt()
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
    public void Log_ASinkTakingEverything_CarriesWhereItWasWrittenFrom()
    {
        using Logger logger = new();
        RecordingSink sink = new(LogLevel.Trace);
        logger.AddSink(sink);

        logger.Log(LogLevel.Information, $"here");

        var e = sink.Events.Single();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(e.MemberName, Is.EqualTo(nameof(Log_ASinkTakingEverything_CarriesWhereItWasWrittenFrom)));
            Assert.That(e.FilePath, Does.EndWith("LoggerExtensionsTests.cs"));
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
    public void Log_AnInterpolationWithNoLogger_ThrowsForTheArgument()
    {
        Logger logger = null!;

        Assert.That(() => logger.Log(LogLevel.Information, $"line {1}"), Throws.ArgumentNullException);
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
    public void Log_AStringWithNoLogger_ThrowsForTheArgument()
    {
        Logger logger = null!;
        string message = "line";

        Assert.That(() => logger.Log(LogLevel.Information, message), Throws.ArgumentNullException);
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

    // A header no sink writes opens no scope, so the lines under it aren't indented under a missing line.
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
    public void BeginScope_WithNoLogger_ThrowsForTheArgument()
    {
        Logger logger = null!;

        Assert.That(() => logger.BeginScope(LogLevel.Information, "header"), Throws.ArgumentNullException);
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
}
