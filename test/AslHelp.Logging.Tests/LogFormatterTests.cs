using NUnit.Framework;
using System;
using System.Globalization;
using System.Text;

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

    // The parts always come in the same order, and the message is written with every combination.
    [TestCase(LogParts.None, "    => found it")]
    [TestCase(LogParts.Timestamp, "    => found it")]
    [TestCase(LogParts.Level, "[warn]     => found it")]
    [TestCase(LogParts.Location, "    => found it (Attach @ PluginBase.cs:127)")]
    [TestCase(LogParts.Timestamp | LogParts.Level, "[warn]     => found it")]
    [TestCase(LogParts.Timestamp | LogParts.Location, "    => found it (Attach @ PluginBase.cs:127)")]
    [TestCase(LogParts.Level | LogParts.Location, "[warn]     => found it (Attach @ PluginBase.cs:127)")]
    [TestCase(LogParts.Timestamp | LogParts.Level | LogParts.Location, "[warn]     => found it (Attach @ PluginBase.cs:127)")]
    public void CreateWithParts_AnyCombination_WritesThePartsInOrder(LogParts parts, string expectedAfterTimestamp)
    {
        DateTime written = new(2026, 10, 28, 12, 0, 0, 250, DateTimeKind.Utc);
        var e = Event("found it") with { Level = LogLevel.Warning, Indent = 2, Timestamp = written };
        string timestamp = $"[{written.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture)}] ";
        string expected = parts.HasFlag(LogParts.Timestamp) ? timestamp + expectedAfterTimestamp : expectedAfterTimestamp;

        Assert.That(LogFormatter.Create(parts)(in e), Is.EqualTo(expected));
    }

    // A bit that no member defines is ignored. Every defined bit still applies.
    [TestCase((LogParts)8, "found it")]
    [TestCase((LogParts)(-1), "[warn] found it (Attach @ PluginBase.cs:127)")]
    public void CreateWithParts_UndefinedBits_AreIgnored(LogParts parts, string expectedAfterTimestamp)
    {
        DateTime written = new(2026, 10, 28, 12, 0, 0, 250, DateTimeKind.Utc);
        var e = Event("found it") with { Level = LogLevel.Warning, Timestamp = written };
        string timestamp = $"[{written.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture)}] ";
        string expected = parts.HasFlag(LogParts.Timestamp) ? timestamp + expectedAfterTimestamp : expectedAfterTimestamp;

        Assert.That(LogFormatter.Create(parts)(in e), Is.EqualTo(expected));
    }

    [Test]
    public void CreateWithParts_None_WritesOnlyTheMessageOutsideAScope()
    {
        var e = Event("found it");

        Assert.That(LogFormatter.Create(LogParts.None)(in e), Is.EqualTo("found it"));
    }

    [Test]
    public void AppendTimestamp_Always_WritesTheLocalTimeInBrackets()
    {
        DateTime written = new(2026, 10, 28, 12, 0, 0, 250, DateTimeKind.Utc);
        LogEvent e = new(LogLevel.Information, "line", "", "", 0) { Timestamp = written };
        StringBuilder sb = new("x");

        LogFormat.AppendTimestamp(sb, e);

        Assert.That(sb.ToString(), Is.EqualTo($"x[{written.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture)}] "));
    }

    [Test]
    public void AppendLevel_Always_WritesTheShortNameInBrackets()
    {
        StringBuilder sb = new();

        LogFormat.AppendLevel(sb, Event("line") with { Level = LogLevel.Warning });

        Assert.That(sb.ToString(), Is.EqualTo("[warn] "));
    }

    [TestCase(0, 2, "=> ", "")]
    [TestCase(1, 2, "=> ", "  => ")]
    [TestCase(3, 1, "-", "   -")]
    [TestCase(2, 3, null, "      ")]
    [TestCase(-1, 2, "=> ", "")]
    [TestCase(0, -1, "=> ", "")]
    public void AppendIndent_ForAnIndent_WritesTheSpacesAndTheMarker(int indent, int indentWidth, string? nestedMarker, string expected)
    {
        StringBuilder sb = new();

        LogFormat.AppendIndent(sb, Event("line") with { Indent = indent }, indentWidth, nestedMarker);

        Assert.That(sb.ToString(), Is.EqualTo(expected));
    }

    [Test]
    public void AppendIndent_WithANegativeWidthInAScope_Throws()
    {
        Assert.That(
            static () => LogFormat.AppendIndent(new StringBuilder(), Event("line") with { Indent = 1 }, -1, "=> "),
            Throws.InstanceOf<ArgumentOutOfRangeException>());
    }

    [Test]
    public void AppendIndent_WithAWidthThatOverflows_Throws()
    {
        Assert.That(
            static () => LogFormat.AppendIndent(new StringBuilder(), Event("line") with { Indent = int.MaxValue }, 2, "=> "),
            Throws.InstanceOf<OverflowException>());
    }

    [TestCase(null, "")]
    [TestCase("plain", "plain")]
    [TestCase("a\r\nb", @"a\r\nb")]
    public void AppendMessage_ForAMessage_WritesItEscaped(string? message, string expected)
    {
        StringBuilder sb = new();

        LogFormat.AppendMessage(sb, Event(message!));

        Assert.That(sb.ToString(), Is.EqualTo(expected));
    }

    [Test]
    public void AppendLocation_ForAMember_WritesTheMemberFileAndLine()
    {
        StringBuilder sb = new();

        LogFormat.AppendLocation(sb, Event("line"));

        Assert.That(sb.ToString(), Is.EqualTo(" (Attach @ PluginBase.cs:127)"));
    }

    [Test]
    public void AppendLocation_WithoutAMember_WritesNothing()
    {
        StringBuilder sb = new();

        LogFormat.AppendLocation(sb, new LogEvent(LogLevel.Information, "line", "", "src/PluginBase.cs", 127));

        Assert.That(sb.ToString(), Is.Empty);
    }

    [Test]
    public void Parts_WithNullBuilder_Throw()
    {
        var e = Event("line");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(() => LogFormat.AppendTimestamp(null!, e), Throws.ArgumentNullException.With.Property("ParamName").EqualTo("builder"));
            Assert.That(() => LogFormat.AppendLevel(null!, e), Throws.ArgumentNullException.With.Property("ParamName").EqualTo("builder"));
            Assert.That(() => LogFormat.AppendIndent(null!, e, 2, "=> "), Throws.ArgumentNullException.With.Property("ParamName").EqualTo("builder"));
            Assert.That(() => LogFormat.AppendMessage(null!, e), Throws.ArgumentNullException.With.Property("ParamName").EqualTo("builder"));
            Assert.That(() => LogFormat.AppendLocation(null!, e), Throws.ArgumentNullException.With.Property("ParamName").EqualTo("builder"));
        }
    }

    [Test]
    public void ToShortName_ForALevel_IsTheNameALineShows()
    {
        Assert.That(LogLevel.Information.ToShortName(), Is.EqualTo("info"));
    }

    // A custom formatter puts the parts in its own order and adds text of its own.
    [Test]
    public void Parts_ComposedByACustomFormatter_WriteTheCustomLine()
    {
        static string format(in LogEvent logEvent)
        {
            StringBuilder sb = new();

            LogFormat.AppendLevel(sb, logEvent);
            LogFormat.AppendIndent(sb, logEvent, indentWidth: 1, nestedMarker: "| ");
            LogFormat.AppendMessage(sb, logEvent);
            LogFormat.AppendLocation(sb, logEvent);

            return sb.Append(" #").Append(logEvent.Level.ToShortName().Trim()).ToString();
        }

        var e = Event("first\nsecond") with { Indent = 2 };

        Assert.That(format(in e), Is.EqualTo(@"[dbug]   | first\nsecond (Attach @ PluginBase.cs:127) #dbug"));
    }

    // Checks the mapping of the level and the timestamp flag to parts: the level always, the timestamp when asked and
    // the location at trace.
    [TestCase(LogLevel.Trace, true, LogParts.Timestamp | LogParts.Level | LogParts.Location)]
    [TestCase(LogLevel.Trace, false, LogParts.Level | LogParts.Location)]
    [TestCase(LogLevel.Debug, true, LogParts.Timestamp | LogParts.Level)]
    [TestCase(LogLevel.Debug, false, LogParts.Level)]
    public void Create_ForALevel_MatchesThePartsOverload(LogLevel minimumLevel, bool includeTimestamp, LogParts parts)
    {
        var e = Event("count: 12") with { Indent = 1, Timestamp = new DateTime(2026, 10, 28, 12, 0, 0, 250, DateTimeKind.Utc) };

        Assert.That(Format(minimumLevel, includeTimestamp, e), Is.EqualTo(LogFormatter.Create(parts)(in e)));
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
