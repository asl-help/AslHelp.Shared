using NUnit.Framework;
using System;
using System.IO;
using System.Linq;
using System.Threading;

namespace AslHelp.Logging.Tests;

[TestFixture]
public class FileSinkTests
{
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
        try
        {
            Directory.Delete(_directory, recursive: true);
        }
        catch (IOException) { }
    }

    [Test]
    public void Dispose_LinesStillQueued_WritesThemBeforeClosing()
    {
        string path = _directory + "/tail.log";

        using (FileSink sink = new(path, LogLevel.Trace, maxLines: 4096, linesToErase: 512))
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

        using (FileSink sink = new(path, LogLevel.Trace, maxLines: 4096, linesToErase: 512))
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
        FileSink sink = new(path, LogLevel.Trace, maxLines: 4096, linesToErase: 512);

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

        using (FileSink sink = new(path, LogLevel.Trace, maxLines: 20, linesToErase: 10))
        {
            for (int i = 0; i < 25; i++)
            {
                sink.Write(new LogEvent(LogLevel.Information, $"line {i}", "", "", 0));
            }
        }

        string[] lines = File.ReadAllLines(path);

        // The 21st line trims the 10 oldest lines and leaves lines 10 to 20, which the last 4 lines follow.
        using (Assert.EnterMultipleScope())
        {
            Assert.That(lines, Has.Length.EqualTo(15));
            Assert.That(lines[0], Does.EndWith("line 10"));
            Assert.That(lines[^1], Does.EndWith("line 24"));
        }
    }

    // The lines a file already has count toward the maximum, so a log that grows over several runs is still trimmed.
    [Test]
    public void Write_ToAFileThatAlreadyHasLines_CountsThemTowardTheMaximum()
    {
        string path = _directory + "/existing.log";
        File.WriteAllLines(path, Enumerable.Range(0, 18).Select(static i => $"old {i}"));

        using (FileSink sink = new(path, LogLevel.Trace, maxLines: 20, linesToErase: 10))
        {
            for (int i = 0; i < 5; i++)
            {
                sink.Write(new LogEvent(LogLevel.Information, $"new {i}", "", "", 0));
            }
        }

        string[] lines = File.ReadAllLines(path);

        // The third new line is the 21st and trims the 10 oldest, which leaves old 10 to 17 and the 5 new lines.
        using (Assert.EnterMultipleScope())
        {
            Assert.That(lines, Has.Length.EqualTo(13));
            Assert.That(lines[0], Is.EqualTo("old 10"));
            Assert.That(lines[^1], Does.EndWith("new 4"));
        }
    }

    // The trim rewrites the file in place, so a reader that opens it without delete sharing doesn't stop the trim.
    [Test]
    public void Write_PastTheMaximumWhileAReaderHoldsTheFile_StillTrims()
    {
        string path = _directory + "/held.log";
        File.WriteAllText(path, "");

        using (FileStream reader = new(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
        using (FileSink sink = new(path, LogLevel.Trace, maxLines: 20, linesToErase: 10))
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

    [Test]
    public void Write_AMessageWithLineBreaks_WritesOneLine()
    {
        string path = _directory + "/breaks.log";

        using (FileSink sink = new(path, LogLevel.Trace, maxLines: 4096, linesToErase: 512))
        {
            sink.Write(new LogEvent(LogLevel.Information, "first\nsecond", "", "", 0));
        }

        Assert.That(File.ReadAllLines(path).Single(), Does.EndWith(@"first\nsecond"));
    }

    // The writer formats after the scope is closed, so the line keeps the depth it was written at.
    [Test]
    public void Write_ALineInsideAScope_WritesItIndented()
    {
        string path = _directory + "/scopes.log";

        using (Logger logger = new())
        {
            var formatter = LogFormatter.Create(LogLevel.Debug, includeTimestamp: false);
            logger.AddSink(new FileSink(path, LogLevel.Debug, maxLines: 4096, linesToErase: 512, formatter));

            using (logger.BeginScope(LogLevel.Information, "Attaching to game"))
            {
                logger.Log(LogLevel.Information, $"count: {12}");
            }
        }

        Assert.That(File.ReadAllLines(path), Is.EqualTo(["[info] Attaching to game", "[info]   => count: 12"]));
    }

    // While the writer is stuck, the full queue drops new lines and counts them, and the writer writes how many once it
    // catches up.
    [Test]
    public void Write_WhileTheQueueIsFull_DropsTheLinesAndWritesHowMany()
    {
        string path = _directory + "/full.log";

        using ManualResetEventSlim entered = new();
        using ManualResetEventSlim release = new();

        string format(in LogEvent logEvent)
        {
            entered.Set();
            release.Wait();

            return logEvent.Message;
        }

        using (FileSink sink = new(path, LogLevel.Trace, maxLines: 100_000, linesToErase: 10_000, format))
        {
            sink.Write(new LogEvent(LogLevel.Information, "first", "", "", 0));
            entered.Wait();

            for (int i = 0; i < 8192 + 5; i++)
            {
                sink.Write(new LogEvent(LogLevel.Information, "queued", "", "", 0));
            }

            release.Set();
        }

        string[] lines = File.ReadAllLines(path);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(lines, Has.Length.EqualTo(1 + 1 + 8192));
            Assert.That(lines[1], Is.EqualTo("The log dropped 5 lines, because the disk fell behind."));
        }
    }

    // A line the caller's formatter throws for is written in the default format, and the writer goes on with the next one.
    [Test]
    public void Write_AFormatterThatThrows_WritesTheLineInTheDefaultFormat()
    {
        string path = _directory + "/throwing.log";

        static string format(in LogEvent logEvent)
        {
            return logEvent.Message == "bad" ? throw new FormatException() : logEvent.Message;
        }

        using (FileSink sink = new(path, LogLevel.Trace, maxLines: 4096, linesToErase: 512, format))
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

    [Test]
    public void Dispose_Twice_DoesNothingTheSecondTime()
    {
        FileSink sink = new(_directory + "/twice.log", LogLevel.Trace, maxLines: 4096, linesToErase: 512);

        sink.Dispose();

        Assert.That(sink.Dispose, Throws.Nothing);
    }

    [Test]
    public void Open_WhileAnotherReaderHoldsTheFile_StillWrites()
    {
        string path = _directory + "/shared.log";
        File.WriteAllText(path, "existing" + Environment.NewLine);

        using FileStream reader = new(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);

        using (FileSink sink = new(path, LogLevel.Trace, maxLines: 4096, linesToErase: 512))
        {
            sink.Write(new LogEvent(LogLevel.Information, "appended", "", "", 0));
        }

        Assert.That(File.ReadAllText(path), Does.Contain("appended"));
    }

    // The sink resolves the path once, so a later change of the current directory doesn't move the log.
    [Test]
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

            using FileSink sink = new("relative.log", LogLevel.Trace, maxLines: 20, linesToErase: 10);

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

    // A path the writer thread couldn't open would drop every line without a trace, so it throws at construction.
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
    public void Construct_WithGarbageBounds_ThrowsForTheArgument()
    {
        string path = _directory + "/bounds.log";

        Assert.That(() => new FileSink(path, LogLevel.Information, maxLines: 0, linesToErase: 1),
            Throws.InstanceOf<ArgumentOutOfRangeException>().With.Property("ParamName").EqualTo("maxLines"));

        Assert.That(() => new FileSink(path, LogLevel.Information, maxLines: 10, linesToErase: 11),
            Throws.InstanceOf<ArgumentOutOfRangeException>().With.Property("ParamName").EqualTo("linesToErase"));
    }

    // Each trim rewrites the whole file, so erasing a line or two at a time would rewrite it for almost every line.
    [TestCase(4096, 255)]
    [TestCase(160, 9)]
    public void Construct_EraseLessThanASixteenthOfTheMaximum_ThrowsForTheArgument(int maxLines, int linesToErase)
    {
        Assert.That(() => new FileSink(_directory + "/few.log", LogLevel.Information, maxLines, linesToErase),
            Throws.InstanceOf<ArgumentOutOfRangeException>().With.Property("ParamName").EqualTo("linesToErase"));
    }
}
