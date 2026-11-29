using NUnit.Framework;
using System;
using System.Globalization;

namespace AslHelp.Logging.Tests;

[TestFixture]
public class LogFormatterTests
{
    [Test]
    public void Create_AboveTraceWithoutATimestamp_WritesTheLevelAndMessage()
    {
        Assert.That(Format(LogLevel.Debug, includeTimestamp: false, Event("attaching")), Is.EqualTo("[dbug] attaching"));
    }

    [Test]
    public void Create_AboveTraceWithATimestamp_WritesTheTimestampWithoutTheLocation()
    {
        Assert.That(Format(LogLevel.Debug, includeTimestamp: true, Event("found it")), Does.Match(@"^\[[0-9-]+ [0-9:.]+\] \[dbug\] found it$"));
    }

    [Test]
    public void Create_AtTraceWithoutATimestamp_WritesTheLocation()
    {
        Assert.That(
            Format(LogLevel.Trace, includeTimestamp: false, Event("found it")),
            Is.EqualTo("[dbug] found it (Attach @ PluginBase.cs:127)"));
    }

    [Test]
    public void Create_AtTraceWithATimestamp_WritesTheMemberFileAndLine()
    {
        Assert.That(
            Format(LogLevel.Trace, includeTimestamp: true, Event("found it")),
            Does.EndWith("[dbug] found it (Attach @ PluginBase.cs:127)"));
    }

    [Test]
    public void Create_AtTraceForALineTheScriptWrote_WritesTheActionAndScript()
    {
        LogEvent e = new(LogLevel.Information, "hello", "startup", "scripts/Script.asl", 42);

        Assert.That(Format(LogLevel.Trace, includeTimestamp: true, e), Does.EndWith("[info] hello (startup @ Script.asl:42)"));
    }

    // A host can record a file name with characters that aren't valid in a path, or a path from another system.
    [TestCase(@"C:\scripts\<Script>.asl")]
    [TestCase("/home/runner/scripts/<Script>.asl")]
    [TestCase("<Script>.asl")]
    public void Create_AtTraceWithAnyFilePath_WritesTheFileName(string filePath)
    {
        LogEvent e = new(LogLevel.Information, "hello", "startup", filePath, 42);

        Assert.That(Format(LogLevel.Trace, includeTimestamp: false, e), Is.EqualTo("[info] hello (startup @ <Script>.asl:42)"));
    }

    [Test]
    public void Create_AtTraceWithoutALine_WritesTheScriptAlone()
    {
        LogEvent e = new(LogLevel.Information, "hello", "startup", "scripts/Script.asl", 0);

        Assert.That(Format(LogLevel.Trace, includeTimestamp: true, e), Does.EndWith("[info] hello (startup @ Script.asl)"));
    }

    [Test]
    public void Create_AtTraceWithoutAMemberName_LeavesTheLocationOut()
    {
        LogEvent e = new(LogLevel.Information, "no caller", "", "", 0);

        Assert.That(Format(LogLevel.Trace, includeTimestamp: true, e), Does.EndWith("[info] no caller"));
    }

    // Every name is the same width, so the level column stays aligned.
    [TestCase(LogLevel.Trace)]
    [TestCase(LogLevel.Debug)]
    [TestCase(LogLevel.Information)]
    [TestCase(LogLevel.Warning)]
    [TestCase(LogLevel.Error)]
    [TestCase(LogLevel.Off)]
    public void Create_AnyLevel_WritesAFourColumnName(LogLevel level)
    {
        LogEvent e = new(level, "line", "", "", 0);

        Assert.That(Format(LogLevel.Debug, includeTimestamp: false, e), Does.Match(@"^\[.{4}\] line$"));
    }

    [TestCase(LogLevel.Trace, "trce")]
    [TestCase(LogLevel.Debug, "dbug")]
    [TestCase(LogLevel.Information, "info")]
    [TestCase(LogLevel.Warning, "warn")]
    [TestCase(LogLevel.Error, "fail")]
    [TestCase(LogLevel.Off, "off ")]
    [TestCase((LogLevel)42, "off ")]
    public void Create_AnyLevel_WritesTheShortNameOfTheLevel(LogLevel level, string shortName)
    {
        LogEvent e = new(level, "line", "", "", 0);

        Assert.That(Format(LogLevel.Debug, includeTimestamp: false, e), Is.EqualTo($"[{shortName}] line"));
    }

    // A sink on a thread of its own formats later, so the line shows when it was written, not when it was formatted.
    [Test]
    public void Create_WithATimestamp_WritesTheTimeOfTheEventInLocalTime()
    {
        DateTime written = new(2026, 10, 28, 12, 0, 0, 250, DateTimeKind.Utc);
        LogEvent e = new(LogLevel.Information, "line", "", "", 0) { Timestamp = written };

        Assert.That(
            Format(LogLevel.Debug, includeTimestamp: true, e),
            Is.EqualTo($"[{written.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture)}] [info] line"));
    }

    // One event stays one line, so a file trim that counts lines erases whole events.
    [Test]
    public void Create_AMessageWithLineBreaks_EscapesThem()
    {
        LogEvent e = new(LogLevel.Information, "first\r\nsecond\nthird", "", "", 0);

        Assert.That(Format(LogLevel.Debug, includeTimestamp: false, e), Is.EqualTo(@"[info] first\r\nsecond\nthird"));
    }

    // The indent goes between the header and the message, so the level column stays aligned.
    [Test]
    public void Create_AnEventInTwoScopes_IndentsTheMessageByTwoLevels()
    {
        var e = Event("count: 12") with { Indent = 2 };

        Assert.That(Format(LogLevel.Debug, includeTimestamp: false, e), Is.EqualTo("[dbug]     => count: 12"));
    }

    // A sink formats on its own thread, where a throw would drop the line, so an event without strings still formats.
    [TestCase(LogLevel.Trace, true)]
    [TestCase(LogLevel.Trace, false)]
    [TestCase(LogLevel.Debug, true)]
    [TestCase(LogLevel.Debug, false)]
    public void Create_ADefaultEvent_WritesTheLevel(LogLevel minimumLevel, bool includeTimestamp)
    {
        LogEvent e = default;

        Assert.That(Format(minimumLevel, includeTimestamp, e), Does.EndWith("[trce] "));
    }

#if NET
    // A sink formats every line it writes, so the formatter allocates the line and nothing else.
    [TestCase(true)]
    [TestCase(false)]
    public void Create_AtTrace_AllocatesOnlyTheLine(bool includeTimestamp)
    {
        var format = LogFormatter.Create(LogLevel.Trace, includeTimestamp);
        LogEvent e = new(LogLevel.Information, "hello", "startup", "scripts/Script.asl", 42);

        _ = format(in e);

        long before = GC.GetAllocatedBytesForCurrentThread();
        string line = format(in e);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        // A string takes its header, two bytes for each character and a terminator, rounded up to eight bytes.
        Assert.That(allocated, Is.LessThanOrEqualTo(32 + (2L * line.Length)));
    }
#endif

    private static LogEvent Event(string message)
    {
        return new(LogLevel.Debug, message, "Attach", "src/PluginBase.cs", 127);
    }

    private static string Format(LogLevel minimumLevel, bool includeTimestamp, LogEvent logEvent)
    {
        return LogFormatter.Create(minimumLevel, includeTimestamp)(in logEvent);
    }
}
