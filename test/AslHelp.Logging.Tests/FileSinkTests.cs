using NUnit.Framework;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace AslHelp.Logging.Tests;

[TestFixture]
public class FileSinkTests
{
    // A lock past any end the file reaches in a test.
    private const long LockLength = 1L << 40;

    private static readonly TimeSpan _patience = TimeSpan.FromSeconds(10);

    private string _directory = null!;

    [SetUp]
    public void CreateDirectory()
    {
        _directory = Path.GetTempPath().Replace('\\', '/') + $"aslhelp-log-{Guid.NewGuid():N}";
        _ = Directory.CreateDirectory(_directory);
    }

    // A writer that a test stopped with a short dispose timeout can have the file open for a moment longer.
    [TearDown]
    public void DeleteDirectory()
    {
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

    // A trim can erase a single line, however large the maximum is.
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

    // The lines a file already has count toward the maximum, so a log that grows over several runs is still trimmed.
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

    // A file far past the maximum is trimmed in 1 pass that erases as many multiples of `linesToErase` as it takes.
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
        UnicodeEncoding encoding = new(bigEndian: false, byteOrderMark: false);

        static string line(int i)
        {
            return $"{i:D5} {new string('x', 97)}";
        }

        using (FileSink sink = new(path, LogLevel.Trace, maxLines: 2000, linesToErase: 1000, MessageOnly(encoding)))
        {
            for (int i = 0; i < 2500; i++)
            {
                sink.Write(new LogEvent(LogLevel.Information, line(i), "", "", 0));
            }
        }

        Assert.That(ReadEncodedLines(path, encoding), Is.EqualTo(Enumerable.Range(1000, 1500).Select(line)));
    }

    // Reads of 7 bytes split the 4 bytes of a UTF-32 line break across 2 reads.
    [Test]
    public void Write_PastTheMaximumWithShortReads_CountsAndTrimsWholeLines()
    {
        string path = _directory + "/short-reads.log";
        UTF32Encoding encoding = new(bigEndian: false, byteOrderMark: true);

        using (FileSink sink = new(path, LogLevel.Trace, maxLines: 20, linesToErase: 10, MessageOnly(encoding), static p => new ShortReadStream(OpenFile(p), 7)))
        {
            for (int i = 0; i < 45; i++)
            {
                sink.Write(new LogEvent(LogLevel.Information, Tricky(i), "", "", 0));
            }
        }

        Assert.That(ReadEncodedLines(path, encoding), Is.EqualTo(Enumerable.Range(30, 15).Select(Tricky)));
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

    // A formatter that writes line breaks adds that many lines to the file, so the trim counts them.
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

    // An event of 3 lines can take the file 3 lines past the maximum, so a trim erases as many multiples as it takes.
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

    // The writer formats after the scope is closed, so the line keeps the depth it was written at.
    [Test]
    public void Write_ALineInsideAScope_WritesItIndented()
    {
        string path = _directory + "/scopes.log";

        using (Logger logger = new())
        {
            FileSinkOptions options = new()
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

    // A formatter of the caller's own is a delegate, so a lambda works without a type around it.
    [Test]
    public void Write_WithALambdaFormatter_WritesTheLineItReturns()
    {
        string path = _directory + "/lambda.log";

        FileSinkOptions options = new()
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

    // While the writer is stuck, the full queue drops new lines and counts them. The writer writes how many once it
    // catches up.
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
            Assert.That(lines[1], Is.EqualTo("Dropped lines: 5 (queue full: 5, failed write: 0, failed format: 0)"));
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

        Assert.That(
            File.ReadAllLines(path),
            Is.EqualTo(["first", "Dropped lines: 6 (queue full: 6, failed write: 0, failed format: 0)", "queued", "queued", "queued", "queued"]));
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
            Assert.That(lines, Has.None.StartsWith("Dropped lines"));
        }
    }

    // A write that waits for room returns once the writer takes the next line. No line is dropped.
    [Test]
    public void Write_WhileTheQueueIsFullInWaitMode_WaitsForRoom()
    {
        string path = _directory + "/wait.log";

        using ManualResetEventSlim entered = new();
        using ManualResetEventSlim release = new();
        using ManualResetEventSlim started = new();

        var options = BlockingOptions(entered, release, queueCapacity: 1, fullMode: FileSinkFullMode.Wait);
        FileSink sink = new(path, LogLevel.Trace, maxLines: 4096, linesToErase: 512, options);

        try
        {
            sink.Write(new LogEvent(LogLevel.Information, "first", "", "", 0));
            WaitFor(entered);

            sink.Write(new LogEvent(LogLevel.Information, "second", "", "", 0));

            var third = Task.Run(() =>
            {
                started.Set();
                sink.Write(new LogEvent(LogLevel.Information, "third", "", "", 0));
            });

            WaitFor(started);
            Assert.That(third.Wait(200), Is.False);

            release.Set();

            Assert.That(third.Wait(_patience), Is.True);
        }
        finally
        {
            release.Set();
            sink.Dispose();
        }

        Assert.That(File.ReadAllLines(path), Is.EqualTo(["first", "second", "third"]));
    }

    // A write that waits for room must not outlive the sink, so disposing releases it and drops its event.
    [Test]
    public void Dispose_WhileAWriteWaitsForRoom_ReleasesTheWriteAndDropsItsEvent()
    {
        string path = _directory + "/release.log";

        using ManualResetEventSlim entered = new();
        using ManualResetEventSlim release = new();
        using ManualResetEventSlim started = new();

        var options = BlockingOptions(entered, release, queueCapacity: 1, fullMode: FileSinkFullMode.Wait);
        FileSink sink = new(path, LogLevel.Trace, maxLines: 4096, linesToErase: 512, options);
        var disposing = Task.CompletedTask;

        try
        {
            sink.Write(new LogEvent(LogLevel.Information, "first", "", "", 0));
            WaitFor(entered);

            sink.Write(new LogEvent(LogLevel.Information, "second", "", "", 0));

            var third = Task.Run(() =>
            {
                started.Set();
                sink.Write(new LogEvent(LogLevel.Information, "third", "", "", 0));
            });

            WaitFor(started);
            Assert.That(third.Wait(200), Is.False);

            disposing = Task.Run(sink.Dispose);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(third.Wait(_patience), Is.True);
                Assert.That(disposing.IsCompleted, Is.False);
            }
        }
        finally
        {
            release.Set();
            sink.Dispose();
        }

        using (Assert.EnterMultipleScope())
        {
            Assert.That(disposing.Wait(_patience), Is.True);
            Assert.That(File.ReadAllLines(path), Is.EqualTo(["first", "second"]));
        }
    }

    // A formatter that writes to its own sink runs on the writer thread, which would wait for itself.
    [Test]
    public void Write_FromTheFormatterWhileTheQueueIsFullInWaitMode_DropsTheLine()
    {
        string path = _directory + "/reentrant.log";

        using ManualResetEventSlim release = new();
        using ManualResetEventSlim written = new();

        FileSink? sink = null;
        int calls = 0;

        string format(in LogEvent logEvent)
        {
            if (Interlocked.Increment(ref calls) == 1)
            {
                _ = release.Wait(_patience);

                sink!.Write(new LogEvent(LogLevel.Information, "from the formatter", "", "", 0));
                written.Set();
            }

            return logEvent.Message;
        }

        FileSinkOptions options = new()
        {
            Formatter = format,
            QueueCapacity = 1,
            FullMode = FileSinkFullMode.Wait,
            DisposeTimeout = Timeout.InfiniteTimeSpan,
        };

        sink = new(path, LogLevel.Trace, maxLines: 4096, linesToErase: 512, options);

        try
        {
            sink.Write(new LogEvent(LogLevel.Information, "first", "", "", 0));
            sink.Write(new LogEvent(LogLevel.Information, "second", "", "", 0));

            release.Set();

            WaitFor(written);
        }
        finally
        {
            release.Set();
            sink.Dispose();
        }

        Assert.That(
            File.ReadAllLines(path),
            Is.EqualTo(["first", "Dropped lines: 1 (queue full: 1, failed write: 0, failed format: 0)", "second"]));
    }

    // The formatter of each sink writes to the other one. 2 writer threads that waited for room would wait for each
    // other.
    [Test]
    public void Write_FromTheFormattersOf2SinksToEachOtherInWaitMode_DoesNotWait()
    {
        using CountdownEvent entered = new(2);
        using ManualResetEventSlim release = new();

        FileSink? first = null;
        FileSink? second = null;

        LogFormatter formatterWritingTo(Func<FileSink> other)
        {
            return (in logEvent) =>
            {
                if (logEvent.Message == "go")
                {
                    entered.Signal();
                    _ = release.Wait(_patience);

                    other().Write(new LogEvent(LogLevel.Information, "crossed", "", "", 0));
                    other().Write(new LogEvent(LogLevel.Information, "crossed", "", "", 0));
                }

                return logEvent.Message;
            };
        }

        FileSinkOptions optionsWritingTo(Func<FileSink> other)
        {
            return new()
            {
                Formatter = formatterWritingTo(other),
                QueueCapacity = 1,
                FullMode = FileSinkFullMode.Wait,
                DisposeTimeout = Timeout.InfiniteTimeSpan,
            };
        }

        first = new(_directory + "/first.log", LogLevel.Trace, maxLines: 4096, linesToErase: 512, optionsWritingTo(() => second!));
        second = new(_directory + "/second.log", LogLevel.Trace, maxLines: 4096, linesToErase: 512, optionsWritingTo(() => first!));

        try
        {
            first.Write(new LogEvent(LogLevel.Information, "go", "", "", 0));
            second.Write(new LogEvent(LogLevel.Information, "go", "", "", 0));

            Assert.That(entered.Wait(_patience), Is.True);

            first.Write(new LogEvent(LogLevel.Information, "fill", "", "", 0));
            second.Write(new LogEvent(LogLevel.Information, "fill", "", "", 0));

            release.Set();

            // Both writers get past the crossed writes before any sink stops, because stopping releases a waiting write.
            Assert.That(WaitUntil(() => HasLine(first.Path, "fill") && HasLine(second.Path, "fill")), Is.True);
        }
        finally
        {
            release.Set();
            first.Dispose();
            second.Dispose();
        }
    }

    // A formatter that disposes its own sink runs on the writer thread, which would wait for itself.
    [Test]
    public void Dispose_FromTheFormatter_DoesNotWaitForItself()
    {
        string path = _directory + "/self.log";

        using ManualResetEventSlim returned = new();

        FileSink? sink = null;

        string format(in LogEvent logEvent)
        {
            if (logEvent.Message == "stop")
            {
                sink!.Dispose();
                returned.Set();
            }

            return logEvent.Message;
        }

        sink = new(path, LogLevel.Trace, maxLines: 4096, linesToErase: 512, new FileSinkOptions { Formatter = format, DisposeTimeout = Timeout.InfiniteTimeSpan });

        try
        {
            sink.Write(new LogEvent(LogLevel.Information, "first", "", "", 0));
            sink.Write(new LogEvent(LogLevel.Information, "stop", "", "", 0));

            WaitFor(returned);
        }
        finally
        {
            sink.Dispose();
        }

        Assert.That(File.ReadAllLines(path), Is.EqualTo(["first", "stop"]));
    }

    // A dispose after one from the writer thread still waits, so the lines are in the file when it returns.
    [Test]
    public void Dispose_AfterADisposeFromTheFormatter_WaitsForTheQueuedLines()
    {
        string path = _directory + "/second-dispose.log";

        using ManualResetEventSlim queued = new();
        using ManualResetEventSlim returned = new();

        FileSink? sink = null;

        string format(in LogEvent logEvent)
        {
            if (logEvent.Message == "stop")
            {
                _ = queued.Wait(_patience);
                sink!.Dispose();
                returned.Set();
            }
            else if (logEvent.Message.StartsWith("after", StringComparison.Ordinal))
            {
                Thread.Sleep(5);
            }

            return logEvent.Message;
        }

        sink = new(path, LogLevel.Trace, maxLines: 4096, linesToErase: 512, new FileSinkOptions { Formatter = format, DisposeTimeout = Timeout.InfiniteTimeSpan });

        try
        {
            sink.Write(new LogEvent(LogLevel.Information, "stop", "", "", 0));

            for (int i = 0; i < 100; i++)
            {
                sink.Write(new LogEvent(LogLevel.Information, $"after {i}", "", "", 0));
            }

            queued.Set();
            WaitFor(returned);
        }
        finally
        {
            sink.Dispose();
        }

        Assert.That(ReadShared(path).Split('\n'), Has.Length.EqualTo(1 + 1 + 100));
    }

    // A second dispose while the first one waits waits too.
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

            // Longer than the default timeout of 2 seconds.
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
        FileSink sink = new(_directory + "/zero.log", LogLevel.Trace, maxLines: 4096, linesToErase: 512, new FileSinkOptions { DisposeTimeout = TimeSpan.Zero });

        sink.Write(new LogEvent(LogLevel.Information, "line", "", "", 0));

        Assert.That(Task.Run(sink.Dispose).Wait(_patience), Is.True);
    }

    // A line the caller's formatter throws for is written in the default format. The writer goes on with the next one.
    [Test]
    public void Write_AFormatterThatThrows_WritesTheLineInTheDefaultFormat()
    {
        string path = _directory + "/throwing.log";

        using (FileSink sink = new(path, LogLevel.Trace, maxLines: 4096, linesToErase: 512, ThrowingForBad()))
        {
            sink.Write(new LogEvent(LogLevel.Information, "bad", "", "", 0));
            sink.Write(new LogEvent(LogLevel.Information, "good", "", "", 0));
        }

        string[] lines = File.ReadAllLines(path);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(lines, Has.Length.EqualTo(2));
            Assert.That(lines[0], Does.Match(@"^\[.+\] \[info\] bad$"));
            Assert.That(lines[1], Is.EqualTo("good"));
        }
    }

    // A line that the default formatter also throws for is counted with the dropped lines, so it doesn't vanish.
    [Test]
    public void Write_ALineBothFormattersThrowFor_CountsItAsDropped()
    {
        string path = _directory + "/unformattable.log";

        using (FileSink sink = new(path, LogLevel.Trace, maxLines: 4096, linesToErase: 512, ThrowingForBad()))
        {
            // The default formatter throws for an indent whose width overflows.
            sink.Write(new LogEvent(LogLevel.Information, "bad", "", "", 0) { Indent = int.MaxValue });
            sink.Write(new LogEvent(LogLevel.Information, "good", "", "", 0));
        }

        Assert.That(
            File.ReadAllLines(path),
            Is.EqualTo(["Dropped lines: 1 (queue full: 0, failed write: 0, failed format: 1)", "good"]));
    }

    // A line the encoding throws for is counted as a failed write. The writer goes on with the next one.
    [TestCaseSource(nameof(StrictEncodings))]
    public void Write_ALineTheEncodingCantEncode_CountsItAsDropped(Encoding encoding, string unencodable)
    {
        string path = _directory + "/strict.log";

        using (FileSink sink = new(path, LogLevel.Trace, maxLines: 4096, linesToErase: 512, MessageOnly(encoding)))
        {
            sink.Write(new LogEvent(LogLevel.Information, unencodable, "", "", 0));
            sink.Write(new LogEvent(LogLevel.Information, "good", "", "", 0));
        }

        Assert.That(
            File.ReadAllLines(path),
            Is.EqualTo(["Dropped lines: 1 (queue full: 0, failed write: 1, failed format: 0)", "good"]));
    }

    // An encoding that writes no bytes for a line break leaves no lines to count, so the writer never trims.
    [Test]
    public void Write_InAnEncodingThatWritesNoBytesForALineBreak_WritesEveryLineWithoutTrimming()
    {
        string path = _directory + "/no-break.log";

        using (FileSink sink = new(path, LogLevel.Trace, maxLines: 20, linesToErase: 10, MessageOnly(new LineBreakFreeEncoding(throwForLineBreaks: false))))
        {
            for (int i = 0; i < 30; i++)
            {
                sink.Write(new LogEvent(LogLevel.Information, $"<{i}>", "", "", 0));
            }
        }

        Assert.That(File.ReadAllText(path), Is.EqualTo(string.Concat(Enumerable.Range(0, 30).Select(static i => $"<{i}>"))));
    }

    // An encoding that throws for a line break is taken the same way as one that writes no bytes for it.
    [Test]
    public void Construct_WithAnEncodingThatThrowsForALineBreak_WritesEveryLineWithoutTrimming()
    {
        string path = _directory + "/strict-break.log";

        using (FileSink sink = new(path, LogLevel.Trace, maxLines: 20, linesToErase: 10, MessageOnly(new LineBreakFreeEncoding(throwForLineBreaks: true))))
        {
            for (int i = 0; i < 30; i++)
            {
                sink.Write(new LogEvent(LogLevel.Information, $"<{i}>", "", "", 0));
            }
        }

        Assert.That(File.ReadAllText(path), Is.EqualTo(string.Concat(Enumerable.Range(0, 30).Select(static i => $"<{i}>"))));
    }

    // 2 sinks for 1 file write each burst at the end, wherever the other one moved it.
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

    // A trim by 1 sink shortens the file. The other one still writes at the new end, without a run of zero bytes.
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

    // 2 sinks that write and trim 1 file at the same time take turns through the lock of the file. No line is torn
    // and no burst is cut by the trim of the other sink.
    [Test]
    public void Write_From2SinksFor1FileAtTheSameTime_KeepsEveryLineWhole()
    {
        string path = _directory + "/shared-race.log";
        UTF8Encoding encoding = new(encoderShouldEmitUTF8Identifier: true);

        static void writeMany(FileSink sink, string name)
        {
            for (int i = 0; i < 3000; i++)
            {
                sink.Write(new LogEvent(LogLevel.Information, $"{name} {i:D4} xxxxxxxxxx", "", "", 0));
            }
        }

        using (FileSink first = new(path, LogLevel.Trace, maxLines: 40, linesToErase: 15, MessageOnly(encoding)))
        using (FileSink second = new(path, LogLevel.Trace, maxLines: 60, linesToErase: 25, MessageOnly(encoding)))
        {
            Assert.That(Task.WaitAll([Task.Run(() => writeMany(first, "first")), Task.Run(() => writeMany(second, "second"))], _patience), Is.True);
        }

        byte[] bytes = File.ReadAllBytes(path);
        string[] lines = ReadEncodedLines(path, encoding);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(bytes, Has.No.Member((byte)0));
            Assert.That(lines, Has.All.Match(@"^(first|second) [0-9]{4} x{10}$"));
            // The last write of either sink counts the lines again and trims the file to its maximum.
            Assert.That(lines, Has.Length.LessThanOrEqualTo(60));
        }
    }

    // 2 sinks that opened an empty file each count only their own lines. The second one finds the end of the file
    // moved, counts the lines again and trims the file.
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

    // A sink that counted lines another sink trimmed away counts the lines again before it trims, so it doesn't erase
    // lines from a file at or below the maximum.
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

            WriteBurst(first, path, "again", written, count: 1);
        }

        Assert.That(File.ReadAllLines(path), Is.EqualTo(written.Skip(5)));
    }

    // A file that was emptied under the sink has only the lines written after that, so the sink counts only those.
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

    // A sink that can't get the lock in time writes without it, so a process that keeps the lock doesn't stop it.
    [Test]
    public void Write_WhileAnotherOwnerHasTheLock_WritesAfterTheLockTimeout()
    {
        string path = _directory + "/locked-out.log";
        string name = "Global\\" + FileSink.GetLockName(Path.GetFullPath(path));

        using ManualResetEventSlim owned = new();
        using ManualResetEventSlim release = new();

        Thread owner = new(() =>
        {
            using Mutex mutex = new(initiallyOwned: false, name);

            _ = mutex.WaitOne();
            owned.Set();

            // Waits longer than the test waits for the line, so the lock is still taken while the test checks.
            _ = release.Wait(TimeSpan.FromMinutes(1));
            mutex.ReleaseMutex();
        });

        owner.Start();
        WaitFor(owned);

        FileSinkOptions options = new()
        {
            Formatter = static (in logEvent) => logEvent.Message,
            LockTimeout = TimeSpan.FromMilliseconds(100),
            DisposeTimeout = Timeout.InfiniteTimeSpan,
        };

        FileSink sink = new(path, LogLevel.Trace, maxLines: 4096, linesToErase: 512, options);

        try
        {
            sink.Write(new LogEvent(LogLevel.Information, "while locked", "", "", 0));

            Assert.That(WaitUntil(() => HasLine(path, "while locked")), Is.True);
        }
        finally
        {
            release.Set();
            _ = owner.Join(_patience);
            sink.Dispose();
        }
    }

    // After the lock timed out once, the writer only checks the lock without waiting, so a file at its maximum doesn't
    // make each later line wait the whole timeout.
    [Test]
    public void Write_ManyLinesAfterALockTimeout_DoesNotWaitForTheLockForEachLine()
    {
        string path = _directory + "/locked-many.log";

        using ManualResetEventSlim owned = new();
        using ManualResetEventSlim release = new();

        var owner = OwnLock(path, owned, release);
        WaitFor(owned);

        FileSinkOptions options = new()
        {
            Formatter = static (in logEvent) => logEvent.Message,
            LockTimeout = TimeSpan.FromMilliseconds(500),
            DisposeTimeout = Timeout.InfiniteTimeSpan,
        };

        FileSink sink = new(path, LogLevel.Trace, maxLines: 10, linesToErase: 5, options);

        try
        {
            for (int i = 0; i < 100; i++)
            {
                sink.Write(new LogEvent(LogLevel.Information, $"line {i}", "", "", 0));
            }

            // 100 lines that each waited 500 ms would take 50 seconds.
            Assert.That(WaitUntil(() => HasLine(path, "line 99")), Is.True);
        }
        finally
        {
            release.Set();
            _ = owner.Join(_patience);
            sink.Dispose();
        }
    }

    // A dispose cuts the wait for the lock short in time to write the queued lines without the lock.
    [Test]
    public void Dispose_WhileAnotherOwnerHasTheLock_WritesTheQueuedLinesWithinTheDisposeTimeout()
    {
        string path = _directory + "/locked-dispose.log";

        using ManualResetEventSlim owned = new();
        using ManualResetEventSlim release = new();

        var owner = OwnLock(path, owned, release);
        WaitFor(owned);

        FileSinkOptions options = new()
        {
            Formatter = static (in logEvent) => logEvent.Message,
            LockTimeout = Timeout.InfiniteTimeSpan,
            DisposeTimeout = TimeSpan.FromSeconds(2),
        };

        FileSink sink = new(path, LogLevel.Trace, maxLines: 4096, linesToErase: 512, options);

        try
        {
            sink.Write(new LogEvent(LogLevel.Information, "queued", "", "", 0));

            using (Assert.EnterMultipleScope())
            {
                Assert.That(Task.Run(sink.Dispose).Wait(_patience), Is.True);
                Assert.That(HasLine(path, "queued"), Is.True);
            }
        }
        finally
        {
            release.Set();
            _ = owner.Join(_patience);
            sink.Dispose();
        }
    }

    // A file that is only written to still takes the lock for each write, so a trim of another sink can't cut it.
    [Test]
    public void Write_ToASeekableStreamThatCantRead_TakesTheLockOfTheFile()
    {
        string path = _directory + "/write-only-lock.log";
        WriteOnlyStream stream = new(new MemoryStream());

        using ManualResetEventSlim owned = new();
        using ManualResetEventSlim release = new();

        var owner = OwnLock(path, owned, release);
        WaitFor(owned);

        FileSink sink = new(path, LogLevel.Trace, maxLines: 4096, linesToErase: 512, MessageOnly(), _ => stream);

        try
        {
            sink.Write(new LogEvent(LogLevel.Information, "line", "", "", 0));

            Thread.Sleep(300);
            Assert.That(stream.Writes, Is.Zero);

            release.Set();

            Assert.That(WaitUntil(() => stream.Writes > 0), Is.True);
        }
        finally
        {
            release.Set();
            _ = owner.Join(_patience);
            sink.Dispose();
        }
    }

    // A stream that can seek but can't read takes appends at its end. It isn't read, counted or trimmed.
    [Test]
    public void Write_ToASeekableStreamThatCantRead_WritesEveryLineWithoutReading()
    {
        MemoryStream target = new();
        UTF8Encoding encoding = new(true);
        WriteOnlyStream stream = new(target);

        using (FileSink sink = new(_directory + "/write-only.log", LogLevel.Trace, maxLines: 2, linesToErase: 1, MessageOnly(encoding), _ => stream))
        {
            for (int i = 0; i < 5; i++)
            {
                sink.Write(new LogEvent(LogLevel.Information, $"line {i}", "", "", 0));
            }
        }

        byte[] expected = [.. encoding.GetPreamble(), .. encoding.GetBytes(string.Concat(Enumerable.Range(0, 5).Select(static i => $"line {i}" + Environment.NewLine)))];

        using (Assert.EnterMultipleScope())
        {
            Assert.That(target.ToArray(), Is.EqualTo(expected));
            Assert.That(stream.Reads, Is.Zero);
        }
    }

    // A write that fails after the preamble reached the stream doesn't make the next write repeat the preamble.
    [Test]
    public void Write_ToAStreamThatCantSeekAfterAFailedWrite_WritesThePreambleOnce()
    {
        MemoryStream target = new();
        UTF8Encoding encoding = new(true);

        using ManualResetEventSlim failed = new();

        FileSink sink = new(_directory + "/pipe-retry.log", LogLevel.Trace, maxLines: 4096, linesToErase: 512, MessageOnly(encoding), _ => new FailingWriteStream(target, failingWrite: 2, failed));

        try
        {
            sink.Write(new LogEvent(LogLevel.Information, "a", "", "", 0));
            WaitFor(failed);
            sink.Write(new LogEvent(LogLevel.Information, "b", "", "", 0));
        }
        finally
        {
            sink.Dispose();
        }

        string text = "Dropped lines: 1 (queue full: 0, failed write: 1, failed format: 0)" + Environment.NewLine + "b" + Environment.NewLine;

        Assert.That(target.ToArray(), Is.EqualTo([.. encoding.GetPreamble(), .. encoding.GetBytes(text)]));
    }

    // An encoding that throws throws before the file is opened, so the file isn't left open.
    [Test]
    public void Construct_WithAnEncodingWhosePreambleThrows_LeavesTheFileClosed()
    {
        string path = _directory + "/throwing-encoding.log";
        File.WriteAllText(path, "");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(
                () => new FileSink(path, LogLevel.Trace, maxLines: 4096, linesToErase: 512, new FileSinkOptions { Encoding = new PreambleThrowingEncoding() }),
                Throws.InvalidOperationException);
            Assert.That(() => File.Delete(path), Throws.Nothing);
        }
    }

    [Test]
    public void Construct_WithANegativeLockTimeoutThatIsntInfinite_Throws()
    {
        FileSinkOptions options = new() { LockTimeout = TimeSpan.FromMilliseconds(-2) };

        Assert.That(
            () => new FileSink(_directory + "/lock-timeout.log", LogLevel.Information, maxLines: 4096, linesToErase: 512, options),
            Throws.InstanceOf<ArgumentOutOfRangeException>().With.Property("ParamName").EqualTo("options.LockTimeout"));
    }

    // A write that fails drops the lines that haven't reached the file. The writer counts them.
    [Test]
    [Platform("Win")]
    [SuppressMessage("Interoperability", "CA1416:Validate platform compatibility", Justification = "The test only runs on Windows.")]
    public void Write_WhileTheFileIsLocked_CountsTheLinesThatDidntReachTheFile()
    {
        string path = _directory + "/locked.log";

        using ManualResetEventSlim entered = new();
        using ManualResetEventSlim release = new();
        using FileStream locker = new(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.ReadWrite);

        FileSink sink = new(path, LogLevel.Trace, maxLines: 4096, linesToErase: 512, LockingOptions(entered, release, locker, unlockAtReport: 1));

        try
        {
            sink.Write(new LogEvent(LogLevel.Information, "gate", "", "", 0));
            WaitFor(entered);

            locker.Lock(0, LockLength);

            sink.Write(new LogEvent(LogLevel.Information, "a", "", "", 0));
            sink.Write(new LogEvent(LogLevel.Information, "b", "", "", 0));
        }
        finally
        {
            release.Set();
            sink.Dispose();
        }

        Assert.That(ReadShared(path), Is.EqualTo("Dropped lines: 3 (queue full: 0, failed write: 3, failed format: 0)" + Environment.NewLine));
    }

    // A report line whose write fails puts its counts back, so the next report still has them.
    [Test]
    [Platform("Win")]
    [SuppressMessage("Interoperability", "CA1416:Validate platform compatibility", Justification = "The test only runs on Windows.")]
    public void Write_AReportLineWhoseWriteFails_KeepsItsCounts()
    {
        string path = _directory + "/locked-report.log";

        using ManualResetEventSlim entered = new();
        using ManualResetEventSlim release = new();
        using FileStream locker = new(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.ReadWrite);

        FileSink sink = new(path, LogLevel.Trace, maxLines: 4096, linesToErase: 512, LockingOptions(entered, release, locker, unlockAtReport: 2, queueCapacity: 4));

        try
        {
            sink.Write(new LogEvent(LogLevel.Information, "gate", "", "", 0));
            WaitFor(entered);

            locker.Lock(0, LockLength);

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

        // The 6 events the full queue dropped stay counted after the failed write of the first report. That write
        // also dropped the gate and the 4 queued events.
        Assert.That(ReadShared(path), Is.EqualTo("Dropped lines: 11 (queue full: 6, failed write: 5, failed format: 0)" + Environment.NewLine));
    }

    [TestCase(0)]
    [TestCase(-1)]
    public void Construct_WithAQueueCapacityBelowOne_Throws(int queueCapacity)
    {
        FileSinkOptions options = new() { QueueCapacity = queueCapacity };

        Assert.That(
            () => new FileSink(_directory + "/capacity.log", LogLevel.Information, maxLines: 4096, linesToErase: 512, options),
            Throws.InstanceOf<ArgumentOutOfRangeException>().With.Property("ParamName").EqualTo("options.QueueCapacity"));
    }

    [Test]
    public void Construct_WithANegativeDisposeTimeoutThatIsntInfinite_Throws()
    {
        FileSinkOptions options = new() { DisposeTimeout = TimeSpan.FromMilliseconds(-2) };

        Assert.That(
            () => new FileSink(_directory + "/timeout.log", LogLevel.Information, maxLines: 4096, linesToErase: 512, options),
            Throws.InstanceOf<ArgumentOutOfRangeException>().With.Property("ParamName").EqualTo("options.DisposeTimeout"));
    }

    [Test]
    public void Options_New_HasTheDefaults()
    {
        FileSinkOptions options = new();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(options.Formatter, Is.Null);
            Assert.That(options.Encoding, Is.Null);
            Assert.That(options.QueueCapacity, Is.EqualTo(8192));
            Assert.That(options.FullMode, Is.EqualTo(FileSinkFullMode.DropNewest));
            Assert.That(options.DisposeTimeout, Is.EqualTo(TimeSpan.FromSeconds(2)));
            Assert.That(options.LockTimeout, Is.EqualTo(TimeSpan.FromSeconds(5)));
        }
    }

    [Test]
    public void Write_WithoutAnEncoding_WritesUtf8WithoutAByteOrderMark()
    {
        string path = _directory + "/default.log";

        using (FileSink sink = new(path, LogLevel.Trace, maxLines: 4096, linesToErase: 512, MessageOnly()))
        {
            sink.Write(new LogEvent(LogLevel.Information, "\u010A", "", "", 0));
        }

        Assert.That(File.ReadAllBytes(path), Is.EqualTo(new UTF8Encoding(false).GetBytes("\u010A" + Environment.NewLine)));
    }

    [TestCaseSource(nameof(Encodings))]
    public void Write_PastTheMaximumInAnEncoding_CountsAndTrimsWholeLines(Encoding encoding)
    {
        string path = _directory + "/encoded.log";

        using (FileSink sink = new(path, LogLevel.Trace, maxLines: 20, linesToErase: 10, MessageOnly(encoding)))
        {
            for (int i = 0; i < 45; i++)
            {
                sink.Write(new LogEvent(LogLevel.Information, Tricky(i), "", "", 0));
            }
        }

        // The trims at the 21st, 31st and 41st line leave lines 30 to 40. The last 4 lines follow them.
        Assert.That(ReadEncodedLines(path, encoding), Is.EqualTo(Enumerable.Range(30, 15).Select(Tricky)));
    }

    // The lines the file already has count toward the maximum. Its preamble stays the only one.
    [TestCaseSource(nameof(Encodings))]
    public void Write_ToAnEncodedFileThatAlreadyHasLines_AppendsWithoutASecondPreamble(Encoding encoding)
    {
        string path = _directory + "/appended.log";
        File.WriteAllLines(path, Enumerable.Range(0, 18).Select(Tricky), encoding);

        using (FileSink sink = new(path, LogLevel.Trace, maxLines: 20, linesToErase: 10, MessageOnly(encoding)))
        {
            for (int i = 18; i < 45; i++)
            {
                sink.Write(new LogEvent(LogLevel.Information, Tricky(i), "", "", 0));
            }
        }

        Assert.That(ReadEncodedLines(path, encoding), Is.EqualTo(Enumerable.Range(30, 15).Select(Tricky)));
    }

    // A file that has content without the preamble doesn't get one.
    [Test]
    public void Write_WithAPreambleToAFileWithContentWithoutIt_AddsNoPreamble()
    {
        string path = _directory + "/no-bom.log";
        File.WriteAllText(path, "old\n");

        using (FileSink sink = new(path, LogLevel.Trace, maxLines: 4096, linesToErase: 512, MessageOnly(new UTF8Encoding(true))))
        {
            sink.Write(new LogEvent(LogLevel.Information, "new", "", "", 0));
        }

        Assert.That(ReadEncodedLines(path, new UTF8Encoding(false)), Is.EqualTo(["old", "new"]));
    }

    // A file with only the preamble, or an empty file, ends up with the preamble once.
    [TestCase(new byte[] { 0xEF, 0xBB, 0xBF })]
    [TestCase(new byte[0])]
    public void Write_WithAPreambleToAFileWithoutLines_StartsItWithThePreambleOnce(byte[] content)
    {
        string path = _directory + "/bom-only.log";
        UTF8Encoding encoding = new(true);
        File.WriteAllBytes(path, content);

        using (FileSink sink = new(path, LogLevel.Trace, maxLines: 20, linesToErase: 10, MessageOnly(encoding)))
        {
            for (int i = 0; i < 25; i++)
            {
                sink.Write(new LogEvent(LogLevel.Information, Tricky(i), "", "", 0));
            }
        }

        Assert.That(ReadEncodedLines(path, encoding), Is.EqualTo(Enumerable.Range(10, 15).Select(Tricky)));
    }

    // A byte order mark the file starts with stays in front of the lines, even when the encoding has no preamble.
    [TestCaseSource(nameof(ByteOrderMarkFiles))]
    public void Write_PastTheMaximumOfAFileWithAByteOrderMark_KeepsTheMark(Encoding fileEncoding, Encoding sinkEncoding)
    {
        string path = _directory + "/kept-bom.log";
        File.WriteAllLines(path, Enumerable.Range(0, 18).Select(Tricky), fileEncoding);

        using (FileSink sink = new(path, LogLevel.Trace, maxLines: 20, linesToErase: 10, MessageOnly(sinkEncoding)))
        {
            for (int i = 18; i < 45; i++)
            {
                sink.Write(new LogEvent(LogLevel.Information, Tricky(i), "", "", 0));
            }
        }

        Assert.That(ReadEncodedLines(path, fileEncoding), Is.EqualTo(Enumerable.Range(30, 15).Select(Tricky)));
    }

    // A UTF-16 file whose first character is U+0000 starts with the bytes of the UTF-32 LE mark. Only the UTF-16 mark
    // fits a sink that writes UTF-16, so the character is a line that a trim erases.
    [Test]
    public void Write_InUtf16ToAFileThatStartsLikeAUtf32Mark_TakesTheUtf16Mark()
    {
        string path = _directory + "/utf16-zero.log";
        UnicodeEncoding fileEncoding = new(bigEndian: false, byteOrderMark: true);
        File.WriteAllLines(path, Enumerable.Range(0, 18).Select(static i => i == 0 ? "\0" : Tricky(i)), fileEncoding);

        using (FileSink sink = new(path, LogLevel.Trace, maxLines: 20, linesToErase: 10, MessageOnly(new UnicodeEncoding(bigEndian: false, byteOrderMark: false))))
        {
            for (int i = 18; i < 45; i++)
            {
                sink.Write(new LogEvent(LogLevel.Information, Tricky(i), "", "", 0));
            }
        }

        Assert.That(ReadEncodedLines(path, fileEncoding), Is.EqualTo(Enumerable.Range(30, 15).Select(Tricky)));
    }

    // A file whose length isn't a whole number of code units stays as it is. The sink appends after the stray bytes.
    [Test]
    public void Write_InUtf16ToAFileWithAnOddLength_KeepsItsBytes()
    {
        string path = _directory + "/odd-kept.log";
        UnicodeEncoding encoding = new(bigEndian: false, byteOrderMark: false);
        byte[] old = Encoding.ASCII.GetBytes("abc\nd");
        File.WriteAllBytes(path, old);

        using (FileSink sink = new(path, LogLevel.Trace, maxLines: 20, linesToErase: 10, MessageOnly(encoding)))
        {
            for (int i = 0; i < 5; i++)
            {
                sink.Write(new LogEvent(LogLevel.Information, Tricky(i), "", "", 0));
            }
        }

        byte[] bytes = File.ReadAllBytes(path);
        string text = encoding.GetString(bytes, old.Length, bytes.Length - old.Length);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(bytes.Take(old.Length), Is.EqualTo(old));
            Assert.That(text, Is.EqualTo(string.Concat(Enumerable.Range(0, 5).Select(static i => Tricky(i) + Environment.NewLine))));
        }
    }

    // The stray bytes sit in front of the first whole code unit, so the first trim erases them with the oldest lines.
    [Test]
    public void Write_InUtf16PastTheMaximumOfAFileWithAnOddLength_TrimsWholeLines()
    {
        string path = _directory + "/odd.log";
        UnicodeEncoding encoding = new(bigEndian: false, byteOrderMark: false);
        File.WriteAllBytes(path, Encoding.ASCII.GetBytes("abc\nd"));

        using (FileSink sink = new(path, LogLevel.Trace, maxLines: 20, linesToErase: 10, MessageOnly(encoding)))
        {
            for (int i = 0; i < 25; i++)
            {
                sink.Write(new LogEvent(LogLevel.Information, Tricky(i), "", "", 0));
            }
        }

        Assert.That(ReadEncodedLines(path, encoding), Is.EqualTo(Enumerable.Range(10, 15).Select(Tricky)));
    }

    // A stream that can't seek, such as a pipe, only gets written to. It gets the preamble once and is never trimmed.
    [Test]
    public void Write_ToAStreamThatCantSeek_WritesEveryLine()
    {
        MemoryStream target = new();
        UTF8Encoding encoding = new(true);

        using (FileSink sink = new(_directory + "/pipe.log", LogLevel.Trace, maxLines: 2, linesToErase: 1, MessageOnly(encoding), _ => new NonSeekableStream(target)))
        {
            for (int i = 0; i < 5; i++)
            {
                sink.Write(new LogEvent(LogLevel.Information, $"line {i}", "", "", 0));
            }
        }

        byte[] expected = [.. encoding.GetPreamble(), .. encoding.GetBytes(string.Concat(Enumerable.Range(0, 5).Select(static i => $"line {i}" + Environment.NewLine)))];

        Assert.That(target.ToArray(), Is.EqualTo(expected));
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

    // The sink resolves the path once, so a later change of the current directory doesn't move the log.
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

    // A path the writer thread couldn't open would drop every line, so it throws at construction.
    [Test]
    public void Construct_WithAnEmptyPath_Throws()
    {
        Assert.That(
            () => new FileSink("", LogLevel.Information, maxLines: 4096, linesToErase: 512),
            Throws.ArgumentException);
    }

    // Only Windows refuses these characters. .NET Framework refuses them in the path, .NET when the file is opened.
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
    public void Construct_WithBoundsOutOfRange_ThrowsForTheArgument()
    {
        string path = _directory + "/bounds.log";

        Assert.That(() => new FileSink(path, LogLevel.Information, maxLines: 0, linesToErase: 1),
            Throws.InstanceOf<ArgumentOutOfRangeException>().With.Property("ParamName").EqualTo("maxLines"));

        Assert.That(() => new FileSink(path, LogLevel.Information, maxLines: 10, linesToErase: 11),
            Throws.InstanceOf<ArgumentOutOfRangeException>().With.Property("ParamName").EqualTo("linesToErase"));
    }

    private static IEnumerable<TestCaseData> Encodings()
    {
        yield return new TestCaseData(new UTF8Encoding(encoderShouldEmitUTF8Identifier: false)).SetArgDisplayNames("UTF-8");
        yield return new TestCaseData(new UTF8Encoding(encoderShouldEmitUTF8Identifier: true)).SetArgDisplayNames("UTF-8 with BOM");
        yield return new TestCaseData(new UnicodeEncoding(bigEndian: false, byteOrderMark: true)).SetArgDisplayNames("UTF-16 LE");
        yield return new TestCaseData(new UnicodeEncoding(bigEndian: true, byteOrderMark: true)).SetArgDisplayNames("UTF-16 BE");
        yield return new TestCaseData(new UnicodeEncoding(bigEndian: false, byteOrderMark: false)).SetArgDisplayNames("UTF-16 LE without BOM");
        yield return new TestCaseData(new UTF32Encoding(bigEndian: false, byteOrderMark: true)).SetArgDisplayNames("UTF-32 LE");
        yield return new TestCaseData(new UTF32Encoding(bigEndian: true, byteOrderMark: true)).SetArgDisplayNames("UTF-32 BE");
    }

    private static IEnumerable<TestCaseData> ByteOrderMarkFiles()
    {
        yield return new TestCaseData(new UTF8Encoding(true), new UTF8Encoding(false))
            .SetArgDisplayNames("UTF-8");
        yield return new TestCaseData(new UnicodeEncoding(bigEndian: false, byteOrderMark: true), new UnicodeEncoding(bigEndian: false, byteOrderMark: false))
            .SetArgDisplayNames("UTF-16 LE");
        yield return new TestCaseData(new UTF32Encoding(bigEndian: true, byteOrderMark: true), new UTF32Encoding(bigEndian: true, byteOrderMark: false))
            .SetArgDisplayNames("UTF-32 BE");
    }

    private static IEnumerable<TestCaseData> StrictEncodings()
    {
        yield return new TestCaseData(new UTF8Encoding(false, throwOnInvalidBytes: true), "lone \uD800")
            .SetArgDisplayNames("UTF-8 and a lone surrogate");
        yield return new TestCaseData(Encoding.GetEncoding("us-ascii", EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback), "\u010A")
            .SetArgDisplayNames("ASCII and U+010A");
    }

    private static IEnumerable<TestCaseData> LongTimeouts()
    {
        yield return new TestCaseData(TimeSpan.MaxValue).SetArgDisplayNames("MaxValue");
        yield return new TestCaseData(TimeSpan.FromMilliseconds(int.MaxValue + 1.0)).SetArgDisplayNames("just past int.MaxValue ms");
    }

    // Puts the bytes of a line break at offsets that aren't on a code unit boundary, in UTF-16 and UTF-32 of both byte
    // orders, because a scan that compares at every offset takes them for a line break.
    private static string Tricky(int i)
    {
        return $"\u010A\u0A00\u0100\u0A0A line {i} \u0A0A\U0001F600";
    }

    // Reads the lines after the preamble. It fails when the file doesn't start with the preamble of the encoding, has
    // a second one later or has a blank line.
    private static string[] ReadEncodedLines(string path, Encoding encoding)
    {
        byte[] bytes = File.ReadAllBytes(path);
        byte[] preamble = encoding.GetPreamble();

        Assert.That(bytes.Take(preamble.Length), Is.EqualTo(preamble));

        string text = encoding.GetString(bytes, preamble.Length, bytes.Length - preamble.Length);

        Assert.That(text.ToCharArray(), Has.No.Member('\uFEFF'));

        List<string> lines = [.. text.Split('\n').Select(static line => line.TrimEnd('\r'))];

        if (lines is [.., ""])
        {
            lines.RemoveAt(lines.Count - 1);
        }

        return [.. lines];
    }

    // Reads the file while a sink has it open for writing.
    private static string ReadShared(string path)
    {
        using FileStream stream = new(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using StreamReader reader = new(stream);

        return reader.ReadToEnd();
    }

    private static bool HasLine(string path, string line)
    {
        return ReadShared(path).Split('\n').Any(l => l.TrimEnd('\r') == line);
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

    // Starts a thread that takes the lock of the file at `path` and keeps it until `release` is set. It waits longer
    // than a test waits for a line, so the lock is still taken while the test checks.
    private static Thread OwnLock(string path, ManualResetEventSlim owned, ManualResetEventSlim release)
    {
        string name = "Global\\" + FileSink.GetLockName(Path.GetFullPath(path));

        Thread owner = new(() =>
        {
            using Mutex mutex = new(initiallyOwned: false, name);

            _ = mutex.WaitOne();
            owned.Set();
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
    private static FileSinkOptions Defaults()
    {
        return new() { DisposeTimeout = Timeout.InfiniteTimeSpan };
    }

    private static FileSinkOptions MessageOnly(Encoding? encoding = null)
    {
        return new() { Formatter = static (in logEvent) => logEvent.Message, Encoding = encoding, DisposeTimeout = Timeout.InfiniteTimeSpan };
    }

    // Writes each `|` of the message as a line break.
    private static FileSinkOptions Splitting()
    {
        return new() { Formatter = static (in logEvent) => logEvent.Message.Replace('|', '\n'), DisposeTimeout = Timeout.InfiniteTimeSpan };
    }

    private static FileSinkOptions ThrowingForBad()
    {
        static string format(in LogEvent logEvent)
        {
            return logEvent.Message == "bad" ? throw new FormatException() : logEvent.Message;
        }

        return new() { Formatter = format, DisposeTimeout = Timeout.InfiniteTimeSpan };
    }

    // Returns options whose formatter blocks on the first line until `release` is set.
    private static FileSinkOptions BlockingOptions(
        ManualResetEventSlim entered,
        ManualResetEventSlim release,
        int? queueCapacity,
        FileSinkFullMode fullMode = FileSinkFullMode.DropNewest,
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
            FullMode = fullMode,
            DisposeTimeout = disposeTimeout ?? Timeout.InfiniteTimeSpan,
        };
    }

    // Returns options whose formatter blocks on the line "gate" until `release` is set. It unlocks the file when it
    // formats the report line with the number `unlockAtReport`. The formatter runs on the writer thread, so every
    // write before that report fails and every write after it reaches the file.
    [SuppressMessage("Interoperability", "CA1416:Validate platform compatibility", Justification = "Only the tests that run on Windows use it.")]
    private static FileSinkOptions LockingOptions(
        ManualResetEventSlim entered,
        ManualResetEventSlim release,
        FileStream locker,
        int unlockAtReport,
        int queueCapacity = 8192)
    {
        int reports = 0;

        string format(in LogEvent logEvent)
        {
            if (logEvent.Message == "gate")
            {
                entered.Set();
                _ = release.Wait(_patience);
            }
            else if (logEvent.Message.StartsWith("Dropped lines", StringComparison.Ordinal) && ++reports == unlockAtReport)
            {
                locker.Unlock(0, LockLength);
            }

            return logEvent.Message;
        }

        return new() { Formatter = format, QueueCapacity = queueCapacity, DisposeTimeout = Timeout.InfiniteTimeSpan };
    }

    // Writes ASCII as single bytes and writes no bytes for a line break, or throws for one.
    private sealed class LineBreakFreeEncoding(bool throwForLineBreaks) : Encoding
    {
        public override int GetByteCount(char[] chars, int index, int count)
        {
            return chars.Skip(index).Take(count).Count(IsWritten);
        }

        public override int GetBytes(char[] chars, int charIndex, int charCount, byte[] bytes, int byteIndex)
        {
            int start = byteIndex;

            foreach (char c in chars.Skip(charIndex).Take(charCount).Where(IsWritten))
            {
                bytes[byteIndex++] = (byte)c;
            }

            return byteIndex - start;
        }

        public override int GetCharCount(byte[] bytes, int index, int count)
        {
            return count;
        }

        public override int GetChars(byte[] bytes, int byteIndex, int byteCount, char[] chars, int charIndex)
        {
            for (int i = 0; i < byteCount; i++)
            {
                chars[charIndex + i] = (char)bytes[byteIndex + i];
            }

            return byteCount;
        }

        public override int GetMaxByteCount(int charCount)
        {
            return charCount;
        }

        public override int GetMaxCharCount(int byteCount)
        {
            return byteCount;
        }

        private bool IsWritten(char c)
        {
            return c is not ('\r' or '\n') || (throwForLineBreaks ? throw new EncoderFallbackException() : false);
        }
    }

    // Takes writes and refuses everything else, like a pipe.
    private sealed class NonSeekableStream(Stream inner) : Stream
    {
        public override bool CanRead => false;

        public override bool CanSeek => false;

        public override bool CanWrite => true;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override void Flush()
        {
            inner.Flush();
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            throw new NotSupportedException();
        }

        public override long Seek(long offset, SeekOrigin origin)
        {
            throw new NotSupportedException();
        }

        public override void SetLength(long value)
        {
            throw new NotSupportedException();
        }

        public override void Write(byte[] buffer, int offset, int count)
        {
            inner.Write(buffer, offset, count);
        }
    }

    // Returns at most `maxRead` bytes from each read.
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

    // Throws for the preamble, like an encoding of the caller's that fails.
    private sealed class PreambleThrowingEncoding : UTF8Encoding
    {
        public override byte[] GetPreamble()
        {
            throw new InvalidOperationException();
        }
    }

    // Takes writes and seeks, and refuses reads, like a file opened for writing only. It counts the writes it took and
    // the reads it refused.
    private sealed class WriteOnlyStream(MemoryStream inner) : Stream
    {
        private int _writes;

        public int Reads { get; private set; }

        public int Writes => Volatile.Read(ref _writes);

        public override bool CanRead => false;

        public override bool CanSeek => true;

        public override bool CanWrite => true;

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
            Reads++;
            throw new NotSupportedException();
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
            _ = Interlocked.Increment(ref _writes);
        }
    }

    // Takes writes like a pipe, and throws for the write with the number `failingWrite`.
    private sealed class FailingWriteStream(MemoryStream inner, int failingWrite, ManualResetEventSlim failed) : Stream
    {
        private int _writes;

        public override bool CanRead => false;

        public override bool CanSeek => false;

        public override bool CanWrite => true;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override void Flush()
        {
            inner.Flush();
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            throw new NotSupportedException();
        }

        public override long Seek(long offset, SeekOrigin origin)
        {
            throw new NotSupportedException();
        }

        public override void SetLength(long value)
        {
            throw new NotSupportedException();
        }

        public override void Write(byte[] buffer, int offset, int count)
        {
            if (++_writes == failingWrite)
            {
                failed.Set();
                throw new IOException();
            }

            inner.Write(buffer, offset, count);
        }
    }
}
