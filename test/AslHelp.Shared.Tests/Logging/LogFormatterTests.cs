using AslHelp.Logging;
using AslHelp.Options;
using NUnit.Framework;
using System;
using System.Globalization;
using System.Reflection;

namespace AslHelp.Tests.Logging;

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

    // A formatted line shows the same name an options file accepts for the level.
    [TestCase(LogLevel.Trace)]
    [TestCase(LogLevel.Debug)]
    [TestCase(LogLevel.Information)]
    [TestCase(LogLevel.Warning)]
    [TestCase(LogLevel.Error)]
    public void Create_AnyLevel_WritesTheAliasOfTheLevel(LogLevel level)
    {
        LogEvent e = new(level, "line", "", "", 0);
        string alias = typeof(LogLevel).GetField(level.ToString())!.GetCustomAttribute<ChoiceAliasAttribute>()!.Alias;

        Assert.That(Format(LogLevel.Debug, includeTimestamp: false, e), Is.EqualTo($"[{alias}] line"));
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

    private static LogEvent Event(string message)
    {
        return new(LogLevel.Debug, message, "Attach", "src/PluginBase.cs", 127);
    }

    private static string Format(LogLevel minimumLevel, bool includeTimestamp, LogEvent logEvent)
    {
        return LogFormatter.Create(minimumLevel, includeTimestamp)(in logEvent);
    }
}
