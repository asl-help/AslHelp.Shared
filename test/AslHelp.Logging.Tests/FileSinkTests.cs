using NUnit.Framework;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.IO.Compression;
using System.IO.Pipes;
using System.Linq;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace AslHelp.Logging.Tests;

[TestFixture]
public class FileSinkTests
{
    private static readonly TimeSpan _patience = TimeSpan.FromSeconds(10);

    private string _directory = null!;

    [SetUp]
    public void CreateDirectory()
    {
        _directory = Path.GetTempPath().Replace('\\', '/') + $"aslhelp-log-{Guid.NewGuid():N}";
        _ = Directory.CreateDirectory(_directory);
    }

    [TearDown]
    public void DeleteDirectory()
    {
        // Tries for 5 seconds, because a writer can still have its file open for a moment after `Dispose` timed out.
        for (int i = 0; i < 50; i++)
        {
            try
            {
                Directory.Delete(_directory, recursive: true);
                return;
            }
            catch (IOException)
            {
                Thread.Sleep(100);
            }
            catch (UnauthorizedAccessException)
            {
                Thread.Sleep(100);
            }
        }

        Assert.Fail($"The folder {_directory} couldn't be deleted, so a writer still has a file in it open.");
    }

    [Test]
    public void Dispose_LinesStillQueued_WritesThemBeforeClosing()
    {
        string path = _directory + "/tail.log";

        using (FileSink sink = new(path, LogLevel.Trace, maxLines: 4096, linesToErase: 512, Defaults()))
        {
            for (int i = 0; i < 200; i++)
            {
                sink.Write(new LogEvent(LogLevel.Information, $"line {i}", "", "", 0));
            }
        }

        Assert.That(File.ReadAllLines(path), Has.Length.EqualTo(200));
    }

    [Test]
    public void Write_AWarning_WritesTheLevelAndTheMessage()
    {
        string path = _directory + "/format.log";

        using (FileSink sink = new(path, LogLevel.Trace, maxLines: 4096, linesToErase: 512, Defaults()))
        {
            sink.Write(new LogEvent(LogLevel.Warning, "careful", "", "", 0));
        }

        string line = File.ReadAllLines(path).Single();

        Assert.That(line, Does.Contain("[warn] careful"));
    }

    [Test]
    public void Write_AfterDispose_DropsTheLineInsteadOfThrowing()
    {
        string path = _directory + "/disposed.log";
        FileSink sink = new(path, LogLevel.Trace, maxLines: 4096, linesToErase: 512, Defaults());

        sink.Write(new LogEvent(LogLevel.Information, "before", "", "", 0));
        sink.Dispose();

        Assert.DoesNotThrow(() => sink.Write(new LogEvent(LogLevel.Information, "after", "", "", 0)));

        string[] lines = File.ReadAllLines(path);

        Assert.That(lines, Has.Length.EqualTo(1));
        Assert.That(lines[0], Does.EndWith("before"));
    }

    [Test]
    public void Write_PastTheMaximum_DropsTheOldestLines()
    {
        string path = _directory + "/rotate.log";

        using (FileSink sink = new(path, LogLevel.Trace, maxLines: 20, linesToErase: 10, Defaults()))
        {
            for (int i = 0; i < 25; i++)
            {
                sink.Write(new LogEvent(LogLevel.Information, $"line {i}", "", "", 0));
            }
        }

        string[] lines = File.ReadAllLines(path);

        // The 21st line trims the 10 oldest lines and leaves lines 10 to 20. The last 4 lines follow them.
        using (Assert.EnterMultipleScope())
        {
            Assert.That(lines, Has.Length.EqualTo(15));
            Assert.That(lines[0], Does.EndWith("line 10"));
            Assert.That(lines[^1], Does.EndWith("line 24"));
        }
    }

    [Test]
    public void Write_PastTheMaximumWithOneLineToErase_ErasesOnlyTheOldestLine()
    {
        string path = _directory + "/one.log";

        using (FileSink sink = new(path, LogLevel.Trace, maxLines: 4096, linesToErase: 1, MessageOnly()))
        {
            for (int i = 0; i < 4100; i++)
            {
                sink.Write(new LogEvent(LogLevel.Information, $"line {i}", "", "", 0));
            }
        }

        string[] lines = File.ReadAllLines(path);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(lines, Has.Length.EqualTo(4096));
            Assert.That(lines[0], Is.EqualTo("line 4"));
            Assert.That(lines[^1], Is.EqualTo("line 4099"));
        }
    }

    [Test]
    public void Write_ToAFileThatAlreadyHasLines_CountsThemTowardTheMaximum()
    {
        string path = _directory + "/existing.log";
        File.WriteAllLines(path, Enumerable.Range(0, 18).Select(static i => $"old {i}"));

        using (FileSink sink = new(path, LogLevel.Trace, maxLines: 20, linesToErase: 10, Defaults()))
        {
            for (int i = 0; i < 5; i++)
            {
                sink.Write(new LogEvent(LogLevel.Information, $"new {i}", "", "", 0));
            }
        }

        string[] lines = File.ReadAllLines(path);

        // The third new line is the 21st and trims the 10 oldest. That leaves old 10 to 17 and the 5 new lines.
        using (Assert.EnterMultipleScope())
        {
            Assert.That(lines, Has.Length.EqualTo(13));
            Assert.That(lines[0], Is.EqualTo("old 10"));
            Assert.That(lines[^1], Does.EndWith("new 4"));
        }
    }

    [Test]
    public void Write_ToAFileFarPastTheMaximum_TrimsItToTheMaximumAtOnce()
    {
        string path = _directory + "/huge.log";
        File.WriteAllLines(path, Enumerable.Range(0, 100_000).Select(static i => $"old {i}"));

        using (FileSink sink = new(path, LogLevel.Trace, maxLines: 100, linesToErase: 10, MessageOnly()))
        {
            for (int i = 0; i < 3; i++)
            {
                sink.Write(new LogEvent(LogLevel.Information, $"new {i}", "", "", 0));
            }
        }

        // The first new line makes 100,001 lines, and the trim erases 99,910 of them.
        string[] expected = [.. Enumerable.Range(99_910, 90).Select(static i => $"old {i}"), "new 0", "new 1", "new 2"];

        Assert.That(File.ReadAllLines(path), Is.EqualTo(expected));
    }

    // The trim rewrites the file in place, so a reader that opens it without delete sharing doesn't stop the trim.
    [Test]
    public void Write_PastTheMaximumWhileAReaderHasTheFileOpen_StillTrims()
    {
        string path = _directory + "/held.log";
        File.WriteAllText(path, "");

        using (FileStream reader = new(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
        using (FileSink sink = new(path, LogLevel.Trace, maxLines: 20, linesToErase: 10, Defaults()))
        {
            for (int i = 0; i < 25; i++)
            {
                sink.Write(new LogEvent(LogLevel.Information, $"line {i}", "", "", 0));
            }
        }

        string[] lines = File.ReadAllLines(path);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(lines, Has.Length.EqualTo(15));
            Assert.That(lines[0], Does.EndWith("line 10"));
            Assert.That(lines[^1], Does.EndWith("line 24"));
        }
    }

    // A file larger than the copy buffer makes the trim read and move it in several pieces.
    [Test]
    public void Write_PastTheMaximumOfALargeFile_TrimsWholeLines()
    {
        string path = _directory + "/large.log";

        static string line(int i)
        {
            return $"{i:D5} {new string('x', 97)}";
        }

        using (FileSink sink = new(path, LogLevel.Trace, maxLines: 2000, linesToErase: 1000, MessageOnly()))
        {
            for (int i = 0; i < 2500; i++)
            {
                sink.Write(new LogEvent(LogLevel.Information, line(i), "", "", 0));
            }
        }

        Assert.That(File.ReadAllLines(path), Is.EqualTo(Enumerable.Range(1000, 1500).Select(line)));
    }

    // Reads of 7 bytes make the count and the trim go through a line in several pieces.
    [Test]
    public void Write_PastTheMaximumWithShortReads_CountsAndTrimsWholeLines()
    {
        string path = _directory + "/short-reads.log";

        using (FileSink sink = new(path, LogLevel.Trace, maxLines: 20, linesToErase: 10, MessageOnly(), static p => new ShortReadStream(OpenFile(p), 7)))
        {
            for (int i = 0; i < 45; i++)
            {
                sink.Write(new LogEvent(LogLevel.Information, $"line {i}", "", "", 0));
            }
        }

        // The trims at the 21st, 31st and 41st line leave lines 30 to 40. The last 4 lines follow them.
        Assert.That(File.ReadAllLines(path), Is.EqualTo(Enumerable.Range(30, 15).Select(static i => $"line {i}")));
    }

    [Test]
    public void Write_AMessageWithLineBreaks_WritesOneLine()
    {
        string path = _directory + "/breaks.log";

        using (FileSink sink = new(path, LogLevel.Trace, maxLines: 4096, linesToErase: 512, Defaults()))
        {
            sink.Write(new LogEvent(LogLevel.Information, "first\nsecond", "", "", 0));
        }

        Assert.That(File.ReadAllLines(path).Single(), Does.EndWith(@"first\nsecond"));
    }

    [Test]
    public void Write_AFormatterThatWritesLineBreaks_CountsEveryLine()
    {
        string path = _directory + "/multiline.log";

        using (FileSink sink = new(path, LogLevel.Trace, maxLines: 4, linesToErase: 2, Splitting()))
        {
            for (int i = 1; i <= 4; i++)
            {
                sink.Write(new LogEvent(LogLevel.Information, $"{i}a|{i}b", "", "", 0));
            }
        }

        // The 3rd and the 4th event each take the file to 6 lines. Each trim erases the oldest event.
        Assert.That(File.ReadAllLines(path), Is.EqualTo(["3a", "3b", "4a", "4b"]));
    }

    [Test]
    public void Write_EventsOfMoreLinesThanATrimErases_KeepsTheFileAtTheMaximum()
    {
        string path = _directory + "/three.log";

        using (FileSink sink = new(path, LogLevel.Trace, maxLines: 4, linesToErase: 2, Splitting()))
        {
            for (int i = 1; i <= 4; i++)
            {
                sink.Write(new LogEvent(LogLevel.Information, $"{i}a|{i}b|{i}c", "", "", 0));
            }
        }

        // The 4th event makes 6 lines, of which the trim erases 2.
        Assert.That(File.ReadAllLines(path), Is.EqualTo(["3c", "4a", "4b", "4c"]));
    }

    // The event fills the buffer, so the append writes it before the queue is empty.
    [Test]
    public void Write_AnEventPastTheBufferAndTheMaximum_TrimsTheFile()
    {
        string path = _directory + "/past-buffer.log";
        string large = new('x', 70_000);

        using (FileSink sink = new(path, LogLevel.Trace, maxLines: 4, linesToErase: 1, Splitting()))
        {
            sink.Write(new LogEvent(LogLevel.Information, $"a|b|{large}|c|d", "", "", 0));
        }

        Assert.That(File.ReadAllLines(path), Is.EqualTo(["b", large, "c", "d"]));
    }

    // The writer formats after the scope is closed, so the line keeps the depth it was written at.
    [Test]
    public void Write_ALineInsideAScope_WritesItIndented()
    {
        string path = _directory + "/scopes.log";

        using (Logger logger = new())
        {
            StreamSinkOptions options = new()
            {
                Formatter = LogFormatter.Create(LogLevel.Debug, includeTimestamp: false),
                DisposeTimeout = Timeout.InfiniteTimeSpan,
            };

            logger.AddSink(new FileSink(path, LogLevel.Debug, maxLines: 4096, linesToErase: 512, options));

            using (logger.BeginScope(LogLevel.Information, "Attaching to game"))
            {
                logger.Log(LogLevel.Information, $"count: {12}");
            }
        }

        Assert.That(File.ReadAllLines(path), Is.EqualTo(["[info] Attaching to game", "[info]   => count: 12"]));
    }

    [Test]
    public void Write_WithALambdaFormatter_WritesTheLineItReturns()
    {
        string path = _directory + "/lambda.log";

        StreamSinkOptions options = new()
        {
            Formatter = static (in e) => $"[game] {e.Message}",
            DisposeTimeout = Timeout.InfiniteTimeSpan,
        };

        using (FileSink sink = new(path, LogLevel.Debug, maxLines: 4096, linesToErase: 512, options))
        {
            sink.Write(new LogEvent(LogLevel.Information, "started", "", "", 0));
        }

        Assert.That(File.ReadAllLines(path), Is.EqualTo(["[game] started"]));
    }

    [Test]
    public void Write_WhileTheQueueIsFull_DropsTheLinesAndWritesHowMany()
    {
        string path = _directory + "/full.log";

        using ManualResetEventSlim entered = new();
        using ManualResetEventSlim release = new();

        FileSink sink = new(path, LogLevel.Trace, maxLines: 100_000, linesToErase: 10_000, BlockingOptions(entered, release, queueCapacity: 8192));

        try
        {
            sink.Write(new LogEvent(LogLevel.Information, "first", "", "", 0));
            WaitFor(entered);

            for (int i = 0; i < 8192 + 5; i++)
            {
                sink.Write(new LogEvent(LogLevel.Information, "queued", "", "", 0));
            }
        }
        finally
        {
            release.Set();
            sink.Dispose();
        }

        string[] lines = File.ReadAllLines(path);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(lines, Has.Length.EqualTo(1 + 1 + 8192));
            Assert.That(lines[1], Does.EndWith("[warn] Dropped lines: 5 (queue full: 5, failed write: 0, failed format: 0)"));
        }
    }

    [Test]
    public void Write_WhileAQueueOfFourIsFull_DropsTheLinesAndWritesHowMany()
    {
        string path = _directory + "/four.log";

        using ManualResetEventSlim entered = new();
        using ManualResetEventSlim release = new();

        FileSink sink = new(path, LogLevel.Trace, maxLines: 4096, linesToErase: 512, BlockingOptions(entered, release, queueCapacity: 4));

        try
        {
            sink.Write(new LogEvent(LogLevel.Information, "first", "", "", 0));
            WaitFor(entered);

            for (int i = 0; i < 10; i++)
            {
                sink.Write(new LogEvent(LogLevel.Information, "queued", "", "", 0));
            }
        }
        finally
        {
            release.Set();
            sink.Dispose();
        }

        string[] lines = File.ReadAllLines(path);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(lines, Has.Length.EqualTo(1 + 1 + 4));
            Assert.That(lines[1], Does.EndWith("[warn] Dropped lines: 6 (queue full: 6, failed write: 0, failed format: 0)"));
        }
    }

    [Test]
    public void Write_WithoutAQueueBound_KeepsEveryLineWhileTheWriterIsStuck()
    {
        string path = _directory + "/unbounded.log";

        using ManualResetEventSlim entered = new();
        using ManualResetEventSlim release = new();

        FileSink sink = new(path, LogLevel.Trace, maxLines: 100_000, linesToErase: 10_000, BlockingOptions(entered, release, queueCapacity: null));

        try
        {
            sink.Write(new LogEvent(LogLevel.Information, "first", "", "", 0));
            WaitFor(entered);

            for (int i = 0; i < 8192 + 5; i++)
            {
                sink.Write(new LogEvent(LogLevel.Information, "queued", "", "", 0));
            }
        }
        finally
        {
            release.Set();
            sink.Dispose();
        }

        string[] lines = File.ReadAllLines(path);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(lines, Has.Length.EqualTo(1 + 8192 + 5));
            Assert.That(lines, Has.None.Contains("Dropped lines"));
        }
    }

    [Test]
    public void Dispose_WhileAnotherDisposeWaits_WaitsToo()
    {
        string path = _directory + "/two-disposes.log";

        using ManualResetEventSlim entered = new();
        using ManualResetEventSlim release = new();

        FileSink sink = new(path, LogLevel.Trace, maxLines: 4096, linesToErase: 512, BlockingOptions(entered, release, queueCapacity: 8192));
        var firstDispose = Task.CompletedTask;
        var secondDispose = Task.CompletedTask;

        try
        {
            sink.Write(new LogEvent(LogLevel.Information, "first", "", "", 0));
            WaitFor(entered);

            firstDispose = Task.Run(sink.Dispose);
            Assert.That(firstDispose.Wait(200), Is.False);

            secondDispose = Task.Run(sink.Dispose);
            Assert.That(secondDispose.Wait(200), Is.False);
        }
        finally
        {
            release.Set();
            sink.Dispose();
        }

        using (Assert.EnterMultipleScope())
        {
            Assert.That(firstDispose.Wait(_patience), Is.True);
            Assert.That(secondDispose.Wait(_patience), Is.True);
            Assert.That(File.ReadAllLines(path), Is.EqualTo(["first"]));
        }
    }

    [Test]
    public void Dispose_WithAShortTimeoutWhileTheWriterIsStuck_Returns()
    {
        string path = _directory + "/short.log";

        using ManualResetEventSlim entered = new();
        using ManualResetEventSlim release = new();

        var options = BlockingOptions(entered, release, queueCapacity: 8192, disposeTimeout: TimeSpan.FromMilliseconds(50));
        FileSink sink = new(path, LogLevel.Trace, maxLines: 4096, linesToErase: 512, options);

        try
        {
            sink.Write(new LogEvent(LogLevel.Information, "first", "", "", 0));
            WaitFor(entered);

            Assert.That(Task.Run(sink.Dispose).Wait(_patience), Is.True);
        }
        finally
        {
            release.Set();
        }
    }

    [Test]
    public void Dispose_WithAnInfiniteTimeout_WaitsForEveryQueuedLine()
    {
        string path = _directory + "/infinite.log";

        using ManualResetEventSlim entered = new();
        using ManualResetEventSlim release = new();

        FileSink sink = new(path, LogLevel.Trace, maxLines: 4096, linesToErase: 512, BlockingOptions(entered, release, queueCapacity: 8192));
        var disposing = Task.CompletedTask;

        try
        {
            sink.Write(new LogEvent(LogLevel.Information, "first", "", "", 0));
            WaitFor(entered);

            for (int i = 0; i < 100; i++)
            {
                sink.Write(new LogEvent(LogLevel.Information, $"line {i}", "", "", 0));
            }

            disposing = Task.Run(sink.Dispose);

            // Waits longer than the default timeout of 2 seconds.
            Assert.That(disposing.Wait(TimeSpan.FromSeconds(2.5)), Is.False);
        }
        finally
        {
            release.Set();
            sink.Dispose();
        }

        using (Assert.EnterMultipleScope())
        {
            Assert.That(disposing.Wait(_patience), Is.True);
            Assert.That(File.ReadAllLines(path), Has.Length.EqualTo(101));
        }
    }

    [TestCaseSource(nameof(LongTimeouts))]
    public void Dispose_WithALongTimeout_WaitsForTheQueuedLines(TimeSpan disposeTimeout)
    {
        string path = _directory + "/long.log";

        using ManualResetEventSlim entered = new();
        using ManualResetEventSlim release = new();

        FileSink sink = new(path, LogLevel.Trace, maxLines: 4096, linesToErase: 512, BlockingOptions(entered, release, queueCapacity: 8192, disposeTimeout: disposeTimeout));
        var disposing = Task.CompletedTask;

        try
        {
            sink.Write(new LogEvent(LogLevel.Information, "line", "", "", 0));
            WaitFor(entered);

            disposing = Task.Run(sink.Dispose);

            Assert.That(disposing.Wait(300), Is.False);
        }
        finally
        {
            release.Set();
            sink.Dispose();
        }

        using (Assert.EnterMultipleScope())
        {
            Assert.That(disposing.Wait(_patience), Is.True);
            Assert.That(File.ReadAllLines(path), Is.EqualTo(["line"]));
        }
    }

    [Test]
    public void Dispose_WithATimeoutOfZero_Returns()
    {
        FileSink sink = new(_directory + "/zero.log", LogLevel.Trace, maxLines: 4096, linesToErase: 512, new StreamSinkOptions { DisposeTimeout = TimeSpan.Zero });

        sink.Write(new LogEvent(LogLevel.Information, "line", "", "", 0));

        Assert.That(Task.Run(sink.Dispose).Wait(_patience), Is.True);
    }

    [TestCase(typeof(IOException))]
    [TestCase(typeof(InvalidOperationException))]
    [Platform("Win")]
    public void Dispose_WithAStreamWhoseDisposeThrows_ReturnsAndClosesTheLock(Type exceptionType)
    {
        string path = _directory + "/throwing-dispose.log";
        string lockName = "Global\\" + FileSink.GetLockName(Path.GetFullPath(path));
        ThrowingDisposeStream stream = new((Exception)Activator.CreateInstance(exceptionType)!);
        FileSink sink = new(path, LogLevel.Trace, maxLines: 4096, linesToErase: 512, Defaults(), _ => stream);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(LockExists(lockName), Is.True);
            Assert.That(Task.Run(sink.Dispose).Wait(_patience), Is.True);
            Assert.That(LockExists(lockName), Is.False);
        }
    }

    // The report line is in the default format, so it doesn't go through the formatter that throws.
    [Test]
    public void Write_WithAFormatterThatThrows_CountsTheLineAsDropped()
    {
        string path = _directory + "/throwing.log";

        StreamSinkOptions options = new()
        {
            Formatter = static (in logEvent) => logEvent.Message == "bad" ? throw new FormatException() : logEvent.Message,
            DisposeTimeout = Timeout.InfiniteTimeSpan,
        };

        using (FileSink sink = new(path, LogLevel.Trace, maxLines: 4096, linesToErase: 512, options))
        {
            sink.Write(new LogEvent(LogLevel.Information, "bad", "", "", 0));
            sink.Write(new LogEvent(LogLevel.Information, "good", "", "", 0));
        }

        string[] lines = File.ReadAllLines(path);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(lines, Has.Length.EqualTo(2));
            Assert.That(lines[0], Does.Match(@"^\[.+\] \[warn\] Dropped lines: 1 \(queue full: 0, failed write: 0, failed format: 1\)$"));
            Assert.That(lines[1], Is.EqualTo("good"));
        }
    }

    [Test]
    public void Write_WithAFormatterThatThrowsForEveryLine_StillWritesTheReportLine()
    {
        string path = _directory + "/always-throwing.log";

        StreamSinkOptions options = new()
        {
            Formatter = static (in _) => throw new FormatException(),
            DisposeTimeout = Timeout.InfiniteTimeSpan,
        };

        using (FileSink sink = new(path, LogLevel.Trace, maxLines: 4096, linesToErase: 512, options))
        {
            sink.Write(new LogEvent(LogLevel.Information, "bad", "", "", 0));
        }

        Assert.That(File.ReadAllLines(path).Single(), Does.EndWith("Dropped lines: 1 (queue full: 0, failed write: 0, failed format: 1)"));
    }

    // The 10 dropped lines make 10 report lines, because the writer reports a drop before it formats the next line.
    [Test]
    public void Write_ReportLinesPastTheMaximum_TrimsThem()
    {
        string path = _directory + "/report-trim.log";

        StreamSinkOptions options = new()
        {
            Formatter = static (in _) => throw new FormatException(),
            DisposeTimeout = Timeout.InfiniteTimeSpan,
        };

        using (FileSink sink = new(path, LogLevel.Trace, maxLines: 4, linesToErase: 1, options))
        {
            for (int i = 0; i < 10; i++)
            {
                sink.Write(new LogEvent(LogLevel.Information, "bad", "", "", 0));
            }
        }

        string[] lines = File.ReadAllLines(path);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(lines, Has.Length.EqualTo(4));
            Assert.That(lines, Has.All.EndsWith("Dropped lines: 1 (queue full: 0, failed write: 0, failed format: 1)"));
        }
    }

    // Code without nullable annotations can pass a formatter that returns null.
    [Test]
    public void Write_WithAFormatterThatReturnsNull_CountsTheLineAsDropped()
    {
        string path = _directory + "/null.log";

        StreamSinkOptions options = new()
        {
            Formatter = static (in logEvent) => logEvent.Message == "bad" ? null! : logEvent.Message,
            DisposeTimeout = Timeout.InfiniteTimeSpan,
        };

        using (FileSink sink = new(path, LogLevel.Trace, maxLines: 4096, linesToErase: 512, options))
        {
            sink.Write(new LogEvent(LogLevel.Information, "bad", "", "", 0));
            sink.Write(new LogEvent(LogLevel.Information, "good", "", "", 0));
        }

        string[] lines = File.ReadAllLines(path);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(lines, Has.Length.EqualTo(2));
            Assert.That(lines[0], Does.EndWith("Dropped lines: 1 (queue full: 0, failed write: 0, failed format: 1)"));
            Assert.That(lines[1], Is.EqualTo("good"));
        }
    }

    [Test]
    public void Write_From2SinksFor1FileInTurns_KeepsTheLinesOfBoth()
    {
        string path = _directory + "/shared-two.log";
        List<string> written = [];

        using (FileSink first = new(path, LogLevel.Trace, maxLines: 4096, linesToErase: 512, MessageOnly()))
        using (FileSink second = new(path, LogLevel.Trace, maxLines: 4096, linesToErase: 512, MessageOnly()))
        {
            for (int round = 0; round < 3; round++)
            {
                WriteBurst(first, path, $"first {round}", written);
                WriteBurst(second, path, $"second {round}", written);
            }
        }

        using (Assert.EnterMultipleScope())
        {
            Assert.That(File.ReadAllBytes(path), Has.No.Member((byte)0));
            Assert.That(File.ReadAllLines(path), Is.EqualTo(written));
        }
    }

    // A write at the old end of a trimmed file would put zero bytes in front of the line.
    [Test]
    public void Write_From2SinksFor1FileInTurnsAcrossATrim_LeavesNoZeroBytes()
    {
        string path = _directory + "/shared-trim.log";
        List<string> written = [];

        using (FileSink first = new(path, LogLevel.Trace, maxLines: 10, linesToErase: 5, MessageOnly()))
        using (FileSink second = new(path, LogLevel.Trace, maxLines: 4096, linesToErase: 512, MessageOnly()))
        {
            for (int round = 0; round < 4; round++)
            {
                WriteBurst(first, path, $"first {round}", written);
                WriteBurst(second, path, $"second {round}", written);
            }
        }

        string[] lines = File.ReadAllLines(path);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(File.ReadAllBytes(path), Has.No.Member((byte)0));
            Assert.That(lines, Is.SubsetOf(written));
            Assert.That(lines, Does.Contain("first 3 4").And.Contain("second 3 4"));
            Assert.That(lines, Has.Length.LessThan(written.Count));
        }
    }

    [Test]
    public void Write_From2SinksFor1FileAtTheSameTime_KeepsEveryLineWhole()
    {
        string path = _directory + "/shared-race.log";

        static void writeMany(FileSink sink, string name)
        {
            for (int i = 0; i < 3000; i++)
            {
                sink.Write(new LogEvent(LogLevel.Information, $"{name} {i:D4} xxxxxxxxxx", "", "", 0));
            }
        }

        using (FileSink first = new(path, LogLevel.Trace, maxLines: 40, linesToErase: 15, MessageOnly()))
        using (FileSink second = new(path, LogLevel.Trace, maxLines: 60, linesToErase: 25, MessageOnly()))
        {
            Assert.That(Task.WaitAll([Task.Run(() => writeMany(first, "first")), Task.Run(() => writeMany(second, "second"))], _patience), Is.True);
        }

        byte[] bytes = File.ReadAllBytes(path);
        string[] lines = File.ReadAllLines(path);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(bytes, Has.No.Member((byte)0));
            Assert.That(lines, Has.All.Match(@"^(first|second) [0-9]{4} x{10}$"));
            // The last write of either sink counts the lines again and trims the file to its maximum.
            Assert.That(lines, Has.Length.LessThanOrEqualTo(60));
        }
    }

    // Each sink only counts its own 8 lines until it finds that the end of the file moved.
    [Test]
    public void Write_From2SinksThatCountedTooFewLines_TrimsTheFileToTheMaximum()
    {
        string path = _directory + "/under-count.log";
        List<string> written = [];

        using (FileSink first = new(path, LogLevel.Trace, maxLines: 10, linesToErase: 5, MessageOnly()))
        using (FileSink second = new(path, LogLevel.Trace, maxLines: 10, linesToErase: 5, MessageOnly()))
        {
            WriteBurst(first, path, "first", written, count: 8);
            WriteBurst(second, path, "second", written, count: 8);
        }

        // The 16 lines are 6 past the maximum, so the trim erases 2 multiples of 5.
        Assert.That(File.ReadAllLines(path), Is.EqualTo(written.Skip(10)));
    }

    [Test]
    public void Write_AfterAnotherSinkTrimmedTheFile_DoesNotTrimAFileBelowTheMaximum()
    {
        string path = _directory + "/over-count.log";
        List<string> written = [];

        using (FileSink first = new(path, LogLevel.Trace, maxLines: 10, linesToErase: 5, MessageOnly()))
        {
            WriteBurst(first, path, "first", written, count: 10);

            using (FileSink second = new(path, LogLevel.Trace, maxLines: 10, linesToErase: 5, MessageOnly()))
            {
                WriteBurst(second, path, "second", written, count: 1);
            }

            // The file has 7 lines after this burst, but the first sink would count 11 if it didn't count them again.
            WriteBurst(first, path, "again", written, count: 1);
        }

        Assert.That(File.ReadAllLines(path), Is.EqualTo(written.Skip(5)));
    }

    [Test]
    public void Write_AfterAnotherSinkTrimmedTheFileToTheSameLength_KeepsTheNewLines()
    {
        string path = _directory + "/same-length.log";
        List<string> written = [];

        using (FileSink first = new(path, LogLevel.Trace, maxLines: 2, linesToErase: 2, MessageOnly()))
        {
            WriteBurst(first, path, "first", written, count: 2);

            // The line is as long as the 2 lines it replaces.
            string line = new('x', string.Join(Environment.NewLine, written).Length);

            using (FileSink second = new(path, LogLevel.Trace, maxLines: 2, linesToErase: 2, MessageOnly()))
            {
                second.Write(new LogEvent(LogLevel.Information, line, "", "", 0));
            }

            written.Add(line);
            first.Write(new LogEvent(LogLevel.Information, "again", "", "", 0));
            written.Add("again");
        }

        Assert.That(File.ReadAllLines(path), Is.EqualTo(written.Skip(2)));
    }

    [Test]
    public void Write_AfterTheFileWasEmptied_CountsOnlyTheNewLines()
    {
        string path = _directory + "/emptied.log";
        List<string> written = [];

        using (FileSink sink = new(path, LogLevel.Trace, maxLines: 10, linesToErase: 5, MessageOnly()))
        {
            WriteBurst(sink, path, "before", written, count: 5);

            using (FileStream emptier = new(path, FileMode.Open, FileAccess.Write, FileShare.ReadWrite))
            {
                emptier.SetLength(0);
            }

            written.Clear();
            WriteBurst(sink, path, "after", written, count: 8);
        }

        Assert.That(File.ReadAllLines(path), Is.EqualTo(written));
    }

    [Test]
    public void Write_WhileAnotherOwnerHasTheLock_WritesAfterTheWaitWithoutATrim()
    {
        string path = _directory + "/locked-out.log";
        List<string> written = [];

        using ManualResetEventSlim owned = new();
        using ManualResetEventSlim release = new();
        using FileSink sink = new(path, LogLevel.Trace, maxLines: 5, linesToErase: 1, MessageOnly());

        WriteBurst(sink, path, "before", written);

        var owner = OwnLock(path, owned, release);

        try
        {
            WaitFor(owned);

            // Only the first of the 10 lines waits 5 seconds for the lock.
            WriteBurst(sink, path, "while locked", written, count: 10);
        }
        finally
        {
            release.Set();
            _ = owner.Join(_patience);
            sink.Dispose();
        }

        Assert.That(File.ReadAllLines(path), Is.EqualTo(written));
    }

    [Test]
    public void Write_AfterTheOwnerOfTheLockEndedWithoutARelease_WritesAndTrims()
    {
        string path = _directory + "/abandoned.log";
        List<string> written = [];

        using (FileSink sink = new(path, LogLevel.Trace, maxLines: 5, linesToErase: 1, MessageOnly()))
        {
            WriteBurst(sink, path, "before", written);

            using Mutex mutex = new(initiallyOwned: false, "Global\\" + FileSink.GetLockName(Path.GetFullPath(path)));
            Thread owner = new(() => mutex.WaitOne());

            owner.Start();
            Assert.That(owner.Join(_patience), Is.True);

            WriteBurst(sink, path, "after", written, count: 1);
        }

        Assert.That(File.ReadAllLines(path), Is.EqualTo(written.Skip(1)));
    }

    [Test]
    public void Dispose_WhileTheWriterWaitsForTheLock_WritesNothingAfterTheDisposeTimeout()
    {
        string path = _directory + "/locked-dispose.log";
        List<string> written = [];

        using ManualResetEventSlim owned = new();
        using ManualResetEventSlim release = new();

        StreamSinkOptions options = new()
        {
            Formatter = static (in logEvent) => logEvent.Message,
            DisposeTimeout = TimeSpan.FromMilliseconds(200),
        };

        FileSink sink = new(path, LogLevel.Trace, maxLines: 4096, linesToErase: 512, options);

        WriteBurst(sink, path, "before", written);

        var owner = OwnLock(path, owned, release);

        try
        {
            WaitFor(owned);
            sink.Write(new LogEvent(LogLevel.Information, "while locked", "", "", 0));

            Assert.That(Task.Run(sink.Dispose).Wait(_patience), Is.True);
        }
        finally
        {
            release.Set();
            _ = owner.Join(_patience);
        }

        using (Assert.EnterMultipleScope())
        {
            Assert.That(WaitUntil(() => IsClosed(path)), Is.True);
            Assert.That(File.ReadAllLines(path), Is.EqualTo(written));
        }
    }

    [Test]
    public void Write_ABurstWhoseWriteFails_CountsTheLinesThatDidntReachTheFile()
    {
        FaultyStream stream = new(failingWrites: 1);

        using ManualResetEventSlim entered = new();
        using ManualResetEventSlim release = new();

        FileSink sink = new(_directory + "/failed.log", LogLevel.Trace, maxLines: 4096, linesToErase: 512, BlockingOptions(entered, release, queueCapacity: 8192), _ => stream);

        try
        {
            sink.Write(new LogEvent(LogLevel.Information, "first", "", "", 0));
            WaitFor(entered);

            sink.Write(new LogEvent(LogLevel.Information, "a", "", "", 0));
            sink.Write(new LogEvent(LogLevel.Information, "b", "", "", 0));
        }
        finally
        {
            release.Set();
            sink.Dispose();
        }

        Assert.That(ReadLines(stream).Single(), Does.EndWith("Dropped lines: 3 (queue full: 0, failed write: 3, failed format: 0)"));
    }

    [Test]
    public void Write_AReportLineWhoseWriteFails_KeepsItsCounts()
    {
        FaultyStream stream = new(failingWrites: 1);

        using ManualResetEventSlim entered = new();
        using ManualResetEventSlim release = new();

        FileSink sink = new(_directory + "/failed-report.log", LogLevel.Trace, maxLines: 4096, linesToErase: 512, BlockingOptions(entered, release, queueCapacity: 4), _ => stream);

        try
        {
            sink.Write(new LogEvent(LogLevel.Information, "first", "", "", 0));
            WaitFor(entered);

            for (int i = 0; i < 10; i++)
            {
                sink.Write(new LogEvent(LogLevel.Information, "queued", "", "", 0));
            }
        }
        finally
        {
            release.Set();
            sink.Dispose();
        }

        // The full queue drops 6 events. The failed write drops the first event, the first report and the 4 queued events.
        Assert.That(ReadLines(stream).Single(), Does.EndWith("Dropped lines: 11 (queue full: 6, failed write: 5, failed format: 0)"));
    }

    // The 3 lines of the failed write would take the file past its maximum if they still counted.
    [Test]
    public void Write_AfterAFailedWrite_DoesNotTrimAFileBelowTheMaximum()
    {
        FaultyStream stream = new("old 0\nold 1\n", failingWrites: 1);

        using ManualResetEventSlim entered = new();
        using ManualResetEventSlim release = new();

        FileSink sink = new(_directory + "/failed-count.log", LogLevel.Trace, maxLines: 5, linesToErase: 1, BlockingOptions(entered, release, queueCapacity: 8192), _ => stream);

        try
        {
            sink.Write(new LogEvent(LogLevel.Information, "first", "", "", 0));
            WaitFor(entered);

            sink.Write(new LogEvent(LogLevel.Information, "a", "", "", 0));
            sink.Write(new LogEvent(LogLevel.Information, "b", "", "", 0));
        }
        finally
        {
            release.Set();
            sink.Dispose();
        }

        Assert.That(ReadLines(stream).Take(2), Is.EqualTo(["old 0", "old 1"]));
    }

    // The count of an empty file comes from the buffer, so the 3 lines of the failed write would cause a trim if they still counted.
    [Test]
    public void Write_AfterAFailedWriteToAnEmptyFile_CountsOnlyTheNewLines()
    {
        FaultyStream stream = new(failingWrites: 1);

        using (FileSink sink = new(_directory + "/failed-empty.log", LogLevel.Trace, maxLines: 4, linesToErase: 1, Splitting(), _ => stream))
        {
            sink.Write(new LogEvent(LogLevel.Information, "a|b|c", "", "", 0));
            Assert.That(WaitUntil(() => stream.Writes == 1), Is.True);

            sink.Write(new LogEvent(LogLevel.Information, "last", "", "", 0));
        }

        string[] lines = ReadLines(stream);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(lines, Has.Length.EqualTo(2));
            Assert.That(lines[0], Does.EndWith("Dropped lines: 1 (queue full: 0, failed write: 1, failed format: 0)"));
            Assert.That(lines[^1], Is.EqualTo("last"));
        }
    }

    [Test]
    public void Write_AfterAWriteThatFailedHalfway_CountsTheLinesInTheFile()
    {
        // Fails after the first line and 1 byte of the second line.
        int bytesBeforeFailure = "first".Length + Environment.NewLine.Length + 1;
        FaultyStream stream = new("old 0\nold 1\nold 2\n", failingWrites: 1, bytesBeforeFailure);

        using ManualResetEventSlim entered = new();
        using ManualResetEventSlim release = new();

        FileSink sink = new(_directory + "/halfway.log", LogLevel.Trace, maxLines: 4, linesToErase: 1, BlockingOptions(entered, release, queueCapacity: 8192), _ => stream);

        try
        {
            sink.Write(new LogEvent(LogLevel.Information, "first", "", "", 0));
            WaitFor(entered);

            sink.Write(new LogEvent(LogLevel.Information, "a", "", "", 0));
        }
        finally
        {
            release.Set();
            sink.Dispose();
        }

        string[] lines = ReadLines(stream);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(lines.Take(3), Is.EqualTo(["old 1", "old 2", "first"]));
            Assert.That(lines.Skip(3).Single(), Does.StartWith("a[").And.EndWith("Dropped lines: 2 (queue full: 0, failed write: 2, failed format: 0)"));
        }
    }

    // The second and the third write fail with a report line in the buffer.
    [Test]
    public void Write_After3FailedWrites_KeepsTheCountsOfEachKind()
    {
        FaultyStream stream = new(failingWrites: 3);

        StreamSinkOptions options = new()
        {
            Formatter = static (in logEvent) => logEvent.Message == "bad" ? throw new FormatException() : logEvent.Message,
            DisposeTimeout = Timeout.InfiniteTimeSpan,
        };

        using (FileSink sink = new(_directory + "/failed-3-times.log", LogLevel.Trace, maxLines: 4096, linesToErase: 512, options, _ => stream))
        {
            sink.Write(new LogEvent(LogLevel.Information, "good", "", "", 0));
            Assert.That(WaitUntil(() => stream.Writes == 1), Is.True);

            sink.Write(new LogEvent(LogLevel.Information, "bad", "", "", 0));
            Assert.That(WaitUntil(() => stream.Writes == 2), Is.True);

            sink.Write(new LogEvent(LogLevel.Information, "good", "", "", 0));
            Assert.That(WaitUntil(() => stream.Writes == 3), Is.True);
        }

        Assert.That(ReadLines(stream).Single(), Does.EndWith("Dropped lines: 3 (queue full: 0, failed write: 2, failed format: 1)"));
    }

    // The writer can't count the lines while reads fail, so the first write after that trims the file.
    [Test]
    public void Write_WhileReadsFail_WritesTheLinesAndTrimsLater()
    {
        FaultyStream stream = new("old 0\nold 1\nold 2\n") { FailsReads = true };

        using (FileSink sink = new(_directory + "/unreadable-count.log", LogLevel.Trace, maxLines: 3, linesToErase: 1, MessageOnly(), _ => stream))
        {
            sink.Write(new LogEvent(LogLevel.Information, "first", "", "", 0));
            Assert.That(WaitUntil(() => stream.Writes == 1), Is.True);

            stream.FailsReads = false;
            sink.Write(new LogEvent(LogLevel.Information, "last", "", "", 0));
        }

        Assert.That(ReadLines(stream), Is.EqualTo(["old 2", "first", "last"]));
    }

    [Test]
    [Platform("Win")]
    public void Write_WithoutTheLock_WritesAndTrims()
    {
        string path = _directory + "/lockless.log";

        // Keeps the sink from opening the lock, because a wait handle of another kind already has its name.
        using EventWaitHandle blocker = new(false, EventResetMode.ManualReset, "Global\\" + FileSink.GetLockName(Path.GetFullPath(path)));

        using (FileSink sink = new(path, LogLevel.Trace, maxLines: 20, linesToErase: 10, MessageOnly()))
        {
            for (int i = 0; i < 25; i++)
            {
                sink.Write(new LogEvent(LogLevel.Information, $"line {i}", "", "", 0));
            }
        }

        Assert.That(File.ReadAllLines(path), Is.EqualTo(Enumerable.Range(10, 15).Select(static i => $"line {i}")));
    }

    [TestCase(0)]
    [TestCase(-1)]
    public void Construct_WithAQueueCapacityBelowOne_Throws(int queueCapacity)
    {
        StreamSinkOptions options = new() { QueueCapacity = queueCapacity };

        Assert.That(
            () => new FileSink(_directory + "/capacity.log", LogLevel.Information, maxLines: 4096, linesToErase: 512, options),
            Throws.InstanceOf<ArgumentOutOfRangeException>().With.Property("ParamName").EqualTo("options.QueueCapacity"));
    }

    [Test]
    public void Construct_WithANegativeDisposeTimeoutThatIsntInfinite_Throws()
    {
        StreamSinkOptions options = new() { DisposeTimeout = TimeSpan.FromMilliseconds(-2) };

        Assert.That(
            () => new FileSink(_directory + "/timeout.log", LogLevel.Information, maxLines: 4096, linesToErase: 512, options),
            Throws.InstanceOf<ArgumentOutOfRangeException>().With.Property("ParamName").EqualTo("options.DisposeTimeout"));
    }

    [Test]
    public void Write_ALineThatIsntAscii_WritesUtf8WithoutAByteOrderMark()
    {
        string path = _directory + "/default.log";

        using (FileSink sink = new(path, LogLevel.Trace, maxLines: 4096, linesToErase: 512, MessageOnly()))
        {
            sink.Write(new LogEvent(LogLevel.Information, "\u010A", "", "", 0));
        }

        Assert.That(File.ReadAllBytes(path), Is.EqualTo(new UTF8Encoding(false).GetBytes("\u010A" + Environment.NewLine)));
    }

    [Test]
    public void Write_ALineWithALoneSurrogate_WritesTheReplacementCharacter()
    {
        string path = _directory + "/surrogate.log";

        using (FileSink sink = new(path, LogLevel.Trace, maxLines: 4096, linesToErase: 512, MessageOnly()))
        {
            sink.Write(new LogEvent(LogLevel.Information, "lone \uD800", "", "", 0));
        }

        Assert.That(File.ReadAllLines(path), Is.EqualTo(["lone \uFFFD"]));
    }

    [Test]
    public void Dispose_Twice_DoesNotThrow()
    {
        FileSink sink = new(_directory + "/twice.log", LogLevel.Trace, maxLines: 4096, linesToErase: 512, Defaults());

        sink.Dispose();

        Assert.That(sink.Dispose, Throws.Nothing);
    }

    [Test]
    public void Open_WhileAnotherReaderHasTheFileOpen_StillWrites()
    {
        string path = _directory + "/shared.log";
        File.WriteAllText(path, "existing" + Environment.NewLine);

        using FileStream reader = new(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);

        using (FileSink sink = new(path, LogLevel.Trace, maxLines: 4096, linesToErase: 512, Defaults()))
        {
            sink.Write(new LogEvent(LogLevel.Information, "appended", "", "", 0));
        }

        Assert.That(File.ReadAllText(path), Does.Contain("appended"));
    }

    [Test]
    [NonParallelizable]
    public void Construct_WithARelativePath_KeepsTheFullPathAfterTheCurrentDirectoryChanges()
    {
        string first = Path.Combine(_directory, "first");
        string second = Path.Combine(_directory, "second");
        _ = Directory.CreateDirectory(first);
        _ = Directory.CreateDirectory(second);

        string currentDirectory = Environment.CurrentDirectory;
        string sinkPath;

        try
        {
            Environment.CurrentDirectory = first;

            using FileSink sink = new("relative.log", LogLevel.Trace, maxLines: 20, linesToErase: 10, Defaults());

            Environment.CurrentDirectory = second;

            for (int i = 0; i < 25; i++)
            {
                sink.Write(new LogEvent(LogLevel.Information, $"line {i}", "", "", 0));
            }

            sinkPath = sink.Path;
        }
        finally
        {
            Environment.CurrentDirectory = currentDirectory;
        }

        using (Assert.EnterMultipleScope())
        {
            Assert.That(sinkPath, Is.EqualTo(Path.GetFullPath(Path.Combine(first, "relative.log"))));
            Assert.That(File.ReadAllLines(sinkPath), Has.Length.EqualTo(15));
            Assert.That(File.Exists(Path.Combine(second, "relative.log")), Is.False);
        }
    }

    [Test]
    public void Construct_WithAnEmptyPath_Throws()
    {
        Assert.That(
            () => new FileSink("", LogLevel.Information, maxLines: 4096, linesToErase: 512),
            Throws.ArgumentException);
    }

    // .NET Framework throws when it resolves the path, .NET when it opens the file.
    [Test]
    [Platform("Win")]
    public void Construct_WithANameTheFileSystemRefuses_Throws()
    {
        Assert.That(
            () => new FileSink(_directory + "/bad|name?.log", LogLevel.Information, maxLines: 4096, linesToErase: 512),
            Throws.InstanceOf<IOException>().Or.InstanceOf<ArgumentException>());
    }

    [Test]
    public void Construct_WithAPathThatIsADirectory_Throws()
    {
        Assert.That(
            () => new FileSink(_directory, LogLevel.Information, maxLines: 4096, linesToErase: 512),
            Throws.InstanceOf<UnauthorizedAccessException>());
    }

    [Test]
    public void Construct_WithAPathThatCantSeek_Throws()
    {
        string path = _directory + "/unseekable.log";
        MemoryStream inner = new();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(
                () => new FileSink(path, LogLevel.Information, maxLines: 4096, linesToErase: 512, options: null, _ => new DeflateStream(inner, CompressionMode.Compress)),
                Throws.TypeOf<NotSupportedException>());

            // The deflate stream closes `inner` when it's disposed.
            Assert.That(inner.CanWrite, Is.False);
        }
    }

    // .NET Framework can't create the directory of a pipe. .NET only opens a two-way pipe.
#if NETFRAMEWORK
    [TestCase(PipeDirection.In, typeof(DirectoryNotFoundException))]
    [TestCase(PipeDirection.InOut, typeof(DirectoryNotFoundException))]
    [TestCase(PipeDirection.Out, typeof(DirectoryNotFoundException))]
#else
    [TestCase(PipeDirection.In, typeof(UnauthorizedAccessException))]
    [TestCase(PipeDirection.InOut, typeof(NotSupportedException))]
    [TestCase(PipeDirection.Out, typeof(UnauthorizedAccessException))]
#endif
    [Platform("Win")]
    public void Construct_WithANamedPipe_Throws(PipeDirection direction, Type exceptionType)
    {
        string name = $"aslhelp-{Guid.NewGuid():N}";

        using NamedPipeServerStream server = new(name, direction);

        Assert.That(
            () => new FileSink(@"\\.\pipe\" + name, LogLevel.Information, maxLines: 4096, linesToErase: 512),
            Throws.TypeOf(exceptionType));
    }

    [Test]
    [Platform("Win")]
    public void Construct_WithTheNullDevice_Throws()
    {
        Assert.That(
            () => new FileSink("NUL", LogLevel.Information, maxLines: 4096, linesToErase: 512),
            Throws.TypeOf<NotSupportedException>());
    }

    // The path is a device path like the one of a pipe, but for a file.
    [Test]
    [Platform("Win")]
    public void Construct_WithAnExtendedPath_CreatesTheDirectoryAndWritesTheFile()
    {
        string path = @"\\?\" + Path.GetFullPath(_directory + "/new/extended.log");

        using (FileSink sink = new(path, LogLevel.Trace, maxLines: 4096, linesToErase: 512, MessageOnly()))
        {
            sink.Write(new LogEvent(LogLevel.Information, "line", "", "", 0));
        }

        Assert.That(File.ReadAllLines(_directory + "/new/extended.log"), Is.EqualTo(["line"]));
    }

    [Test]
    [Platform("Win")]
    [SuppressMessage("Interoperability", "CA1416:Validate platform compatibility", Justification = "The test only runs on Windows.")]
    public void Construct_WithAFileThatCantBeRead_Throws()
    {
        FileInfo file = new(_directory + "/unreadable.log");
        file.Create().Dispose();

        var security = file.GetAccessControl();
        security.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(WellKnownSidType.WorldSid, null), FileSystemRights.ReadData, AccessControlType.Deny));
        file.SetAccessControl(security);

        Assert.That(
            () => new FileSink(file.FullName, LogLevel.Information, maxLines: 4096, linesToErase: 512),
            Throws.InstanceOf<UnauthorizedAccessException>());
    }

    [Test]
    public void Construct_WithBoundsOutOfRange_ThrowsForTheArgument()
    {
        string path = _directory + "/bounds.log";

        Assert.That(() => new FileSink(path, LogLevel.Information, maxLines: 0, linesToErase: 1),
            Throws.InstanceOf<ArgumentOutOfRangeException>().With.Property("ParamName").EqualTo("maxLines"));

        Assert.That(() => new FileSink(path, LogLevel.Information, maxLines: 10, linesToErase: 11),
            Throws.InstanceOf<ArgumentOutOfRangeException>().With.Property("ParamName").EqualTo("linesToErase"));
    }

    [TestCase(null, 0, 0, 0, "path")]
    [TestCase("new.log", 0, 0, 0, "maxLines")]
    [TestCase("new.log", 1, 0, 0, "linesToErase")]
    [TestCase("new.log", 1, 2, 0, "linesToErase")]
    [TestCase("new.log", 1, 1, 0, "options.QueueCapacity")]
    [TestCase("new.log", 1, 1, 1, "options.DisposeTimeout")]
    public void Construct_WithSeveralBadArguments_ThrowsForTheFirstBeforeItTouchesTheDisk(
        string? fileName,
        int maxLines,
        int linesToErase,
        int queueCapacity,
        string paramName)
    {
        string directory = _directory + "/new";
        string path = fileName is null ? null! : Path.Combine(directory, fileName);
        StreamSinkOptions options = new() { QueueCapacity = queueCapacity, DisposeTimeout = TimeSpan.FromMilliseconds(-2) };
        int opened = 0;

        Stream openStream(string _)
        {
            opened++;
            return new MemoryStream();
        }

        using (Assert.EnterMultipleScope())
        {
            Assert.That(
                () => new FileSink(path, LogLevel.Information, maxLines, linesToErase, options, openStream),
                Throws.InstanceOf<ArgumentException>().With.Property("ParamName").EqualTo(paramName));

            Assert.That(opened, Is.Zero);
            Assert.That(Directory.Exists(directory), Is.False);
        }
    }

    private static IEnumerable<TestCaseData> LongTimeouts()
    {
        yield return new TestCaseData(TimeSpan.MaxValue).SetArgDisplayNames("MaxValue");
        yield return new TestCaseData(TimeSpan.FromMilliseconds(int.MaxValue + 1.0)).SetArgDisplayNames("just past int.MaxValue ms");
    }

    // Reads the file while a sink has it open for writing.
    private static string ReadShared(string path)
    {
        using FileStream stream = new(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using StreamReader reader = new(stream);

        return reader.ReadToEnd();
    }

    private static string[] ReadLines(MemoryStream stream)
    {
        return Encoding.UTF8.GetString(stream.ToArray()).Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries);
    }

    private static bool HasLine(string path, string line)
    {
        return ReadShared(path).Split('\n').Any(l => l.TrimEnd('\r') == line);
    }

    // Opens the file without sharing, which fails on Windows while the writer has it open.
    private static bool IsClosed(string path)
    {
        try
        {
            using FileStream stream = new(path, FileMode.Open, FileAccess.Read, FileShare.None);
            return true;
        }
        catch (IOException)
        {
            return false;
        }
    }

    private static bool LockExists(string lockName)
    {
        bool exists = Mutex.TryOpenExisting(lockName, out var mutex);
        mutex?.Dispose();

        return exists;
    }

    private static bool WaitUntil(Func<bool> condition)
    {
        var stopwatch = Stopwatch.StartNew();

        while (!condition())
        {
            if (stopwatch.Elapsed > _patience)
            {
                return false;
            }

            Thread.Sleep(10);
        }

        return true;
    }

    private static void WaitFor(ManualResetEventSlim signal)
    {
        Assert.That(signal.Wait(_patience), Is.True);
    }

    // Writes `count` lines and waits until the last one is in the file, so the next burst of the other sink comes after it.
    private static void WriteBurst(FileSink sink, string path, string prefix, List<string> written, int count = 5)
    {
        for (int i = 0; i < count; i++)
        {
            string line = $"{prefix} {i}";

            sink.Write(new LogEvent(LogLevel.Information, line, "", "", 0));
            written.Add(line);
        }

        Assert.That(WaitUntil(() => HasLine(path, $"{prefix} {count - 1}")), Is.True);
    }

    private static Thread OwnLock(string path, ManualResetEventSlim owned, ManualResetEventSlim release)
    {
        string name = "Global\\" + FileSink.GetLockName(Path.GetFullPath(path));

        Thread owner = new(() =>
        {
            using Mutex mutex = new(initiallyOwned: false, name);

            _ = mutex.WaitOne();
            owned.Set();

            // Waits longer than a test waits for a line, so the lock is still taken while the test checks.
            _ = release.Wait(TimeSpan.FromMinutes(1));
            mutex.ReleaseMutex();
        });

        owner.Start();
        return owner;
    }

    private static FileStream OpenFile(string path)
    {
        return new(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.ReadWrite, bufferSize: 1);
    }

    // Waits for every queued line on dispose, so a busy machine can't make the sink drop lines a test checks.
    private static StreamSinkOptions Defaults()
    {
        return new() { DisposeTimeout = Timeout.InfiniteTimeSpan };
    }

    private static StreamSinkOptions MessageOnly()
    {
        return new() { Formatter = static (in logEvent) => logEvent.Message, DisposeTimeout = Timeout.InfiniteTimeSpan };
    }

    // Writes each `|` of the message as a line break.
    private static StreamSinkOptions Splitting()
    {
        return new() { Formatter = static (in logEvent) => logEvent.Message.Replace('|', '\n'), DisposeTimeout = Timeout.InfiniteTimeSpan };
    }

    // Returns options whose formatter blocks on the first line until `release` is set.
    private static StreamSinkOptions BlockingOptions(
        ManualResetEventSlim entered,
        ManualResetEventSlim release,
        int? queueCapacity,
        TimeSpan? disposeTimeout = null)
    {
        int calls = 0;

        string format(in LogEvent logEvent)
        {
            if (Interlocked.Increment(ref calls) == 1)
            {
                entered.Set();
                _ = release.Wait(_patience);
            }

            return logEvent.Message;
        }

        return new()
        {
            Formatter = format,
            QueueCapacity = queueCapacity,
            DisposeTimeout = disposeTimeout ?? Timeout.InfiniteTimeSpan,
        };
    }

    private sealed class ShortReadStream(Stream inner, int maxRead) : Stream
    {
        public override bool CanRead => inner.CanRead;

        public override bool CanSeek => inner.CanSeek;

        public override bool CanWrite => inner.CanWrite;

        public override long Length => inner.Length;

        public override long Position
        {
            get => inner.Position;
            set => inner.Position = value;
        }

        public override void Flush()
        {
            inner.Flush();
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            return inner.Read(buffer, offset, Math.Min(count, maxRead));
        }

        public override long Seek(long offset, SeekOrigin origin)
        {
            return inner.Seek(offset, origin);
        }

        public override void SetLength(long value)
        {
            inner.SetLength(value);
        }

        public override void Write(byte[] buffer, int offset, int count)
        {
            inner.Write(buffer, offset, count);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                inner.Dispose();
            }

            base.Dispose(disposing);
        }
    }

    // Writes the first `bytesBeforeFailure` bytes of each of the first `failingWrites` writes and then throws.
    private sealed class FaultyStream : MemoryStream
    {
        private readonly int _bytesBeforeFailure;
        private readonly int _failingWrites;

        private volatile bool _failsReads;
        private volatile int _writes;

        public FaultyStream(string content = "", int failingWrites = 0, int bytesBeforeFailure = 0)
        {
            byte[] bytes = Encoding.UTF8.GetBytes(content);

            base.Write(bytes, 0, bytes.Length);

            _bytesBeforeFailure = bytesBeforeFailure;
            _failingWrites = failingWrites;
        }

        public bool FailsReads
        {
            get => _failsReads;
            set => _failsReads = value;
        }

        // Counts every write, also a failed write.
        public int Writes => _writes;

        public override int Read(byte[] buffer, int offset, int count)
        {
            return FailsReads ? throw new IOException() : base.Read(buffer, offset, count);
        }

        public override void Write(byte[] buffer, int offset, int count)
        {
            bool fails = _writes < _failingWrites;

            base.Write(buffer, offset, fails ? _bytesBeforeFailure : count);
            _writes++;

            if (fails)
            {
                throw new IOException();
            }
        }
    }

    private sealed class ThrowingDisposeStream(Exception exception) : MemoryStream
    {
        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);
            throw exception;
        }
    }
}
