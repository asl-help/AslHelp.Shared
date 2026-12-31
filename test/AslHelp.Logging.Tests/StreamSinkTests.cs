using NUnit.Framework;
using System;
using System.Collections.Concurrent;
using System.IO;
using System.Runtime.CompilerServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace AslHelp.Logging.Tests;

[TestFixture]
public class StreamSinkTests
{
    private static readonly TimeSpan _patience = TimeSpan.FromSeconds(10);

    [Test]
    public void Options_New_HasTheDefaults()
    {
        StreamSinkOptions options = new();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(options.Formatter, Is.Null);
            Assert.That(options.QueueCapacity, Is.EqualTo(8192));
            Assert.That(options.DisposeTimeout, Is.EqualTo(TimeSpan.FromSeconds(2)));
        }
    }

    [Test]
    public void Write_ToAStream_WritesEveryLine()
    {
        MemoryStream stream = new();

        using (StreamSink sink = new(stream, LogLevel.Trace, MessageOnly()))
        {
            sink.Write(new LogEvent(LogLevel.Information, "first", "", "", 0));
            sink.Write(new LogEvent(LogLevel.Information, "\u010A", "", "", 0));
        }

        Assert.That(stream.ToArray(), Is.EqualTo(new UTF8Encoding(false).GetBytes($"first{Environment.NewLine}\u010A{Environment.NewLine}")));
    }

    [Test]
    public void Write_ABurst_FlushesTheStream()
    {
        using SignalingStream stream = new();
        using StreamSink sink = new(stream, LogLevel.Trace, MessageOnly());

        sink.Write(new LogEvent(LogLevel.Information, "line", "", "", 0));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(stream.Flushed.Wait(_patience), Is.True);
            Assert.That(ReadText(stream), Is.EqualTo($"line{Environment.NewLine}"));
        }
    }

    // Queues the next line before the large line is formatted, because an empty queue would flush the stream too.
    [Test]
    public void Write_ALineThatFillsTheBuffer_FlushesTheStreamBeforeTheNextLine()
    {
        using ManualResetEventSlim queued = new();
        using SignalingStream stream = new();

        bool flushed = false;

        string format(in LogEvent logEvent)
        {
            if (logEvent.Message == "large")
            {
                _ = queued.Wait(_patience);
                return new string('x', 100_000);
            }

            flushed = stream.Flushed.Wait(_patience);
            return logEvent.Message;
        }

        using (StreamSink sink = new(stream, LogLevel.Trace, new StreamSinkOptions { Formatter = format, DisposeTimeout = Timeout.InfiniteTimeSpan }))
        {
            sink.Write(new LogEvent(LogLevel.Information, "large", "", "", 0));
            sink.Write(new LogEvent(LogLevel.Information, "next", "", "", 0));
            queued.Set();
        }

        Assert.That(flushed, Is.True);
    }

    [Test]
    public void Write_WithoutOptions_WritesTheDefaultFormatOfTheLevel()
    {
        using SignalingStream stream = new();
        using StreamSink sink = new(stream, LogLevel.Trace);

        sink.Write(new LogEvent(LogLevel.Information, "line", "Attach", "Player.cs", 12));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(sink.MinimumLevel, Is.EqualTo(LogLevel.Trace));
            Assert.That(stream.Flushed.Wait(_patience), Is.True);
            Assert.That(ReadText(stream), Does.Match(@"^\[.+\] \[info\] line \(Attach @ Player\.cs:12\)\r?\n$"));
        }
    }

    [TestCase(true)]
    [TestCase(false)]
    public void Write_ToAStream_NeverSeeksOrReads(bool canSeek)
    {
        AppendOnlyStream stream = new(canSeek);

        using (StreamSink sink = new(stream, LogLevel.Trace, MessageOnly()))
        {
            sink.Write(new LogEvent(LogLevel.Information, "line", "", "", 0));
        }

        using (Assert.EnterMultipleScope())
        {
            Assert.That(ReadText(stream.Content), Is.EqualTo($"line{Environment.NewLine}"));
            Assert.That(stream.UnexpectedCalls, Is.Empty);
        }
    }

    [Test]
    public void Write_ToAStreamWhoseWriteThrows_CountsTheLinesAsDropped()
    {
        FaultyStream stream = new(failingWrites: 1) { Failure = new InvalidOperationException() };

        using (StreamSink sink = new(stream, LogLevel.Trace, MessageOnly()))
        {
            sink.Write(new LogEvent(LogLevel.Information, "line", "", "", 0));
        }

        Assert.That(ReadText(stream), Does.EndWith($"Dropped lines: 1 (queue full: 0, failed write: 1, failed format: 0){Environment.NewLine}"));
    }

    [Test]
    public void Write_AfterAFailedWrite_WritesTheReportLineAndTheNextLine()
    {
        FaultyStream stream = new(failingWrites: 1) { Failure = new InvalidOperationException() };

        using (StreamSink sink = new(stream, LogLevel.Trace, MessageOnly()))
        {
            sink.Write(new LogEvent(LogLevel.Information, "first", "", "", 0));
            Assert.That(SpinWait.SpinUntil(() => stream.Writes == 1, _patience), Is.True);

            sink.Write(new LogEvent(LogLevel.Information, "second", "", "", 0));
        }

        Assert.That(ReadText(stream), Does.Match(@"^\[.+\] \[warn\] Dropped lines: 1 \(.+\)\r?\nsecond\r?\n$"));
    }

    // Counts the line even though the stream has it, because a failed flush can lose it.
    [Test]
    public void Write_ToAStreamWhoseFlushThrows_CountsTheLinesAsDropped()
    {
        FaultyStream stream = new() { FailingFlushes = 1, Failure = new InvalidOperationException() };

        using (StreamSink sink = new(stream, LogLevel.Trace, MessageOnly()))
        {
            sink.Write(new LogEvent(LogLevel.Information, "line", "", "", 0));
        }

        Assert.That(ReadText(stream), Does.EndWith($"Dropped lines: 1 (queue full: 0, failed write: 1, failed format: 0){Environment.NewLine}"));
    }

    [Test]
    public void Dispose_ByDefault_ClosesTheStream()
    {
        MemoryStream stream = new();

        new StreamSink(stream, LogLevel.Trace, MessageOnly()).Dispose();

        Assert.That(stream.CanWrite, Is.False);
    }

    [Test]
    public void Dispose_WithLeaveOpen_WritesTheQueuedLinesAndLeavesTheStreamOpen()
    {
        using MemoryStream inner = new();
        using BufferedStream stream = new(inner);

        using (StreamSink sink = new(stream, LogLevel.Trace, MessageOnly(), leaveOpen: true))
        {
            sink.Write(new LogEvent(LogLevel.Information, "line", "", "", 0));
        }

        using (Assert.EnterMultipleScope())
        {
            Assert.That(ReadText(inner), Is.EqualTo($"line{Environment.NewLine}"));
            Assert.That(stream.CanWrite, Is.True);
        }
    }

    [Test]
    public void Dispose_WithAStreamWhoseDisposeThrows_Returns()
    {
        StreamSink sink = new(new ThrowingDisposeStream(new InvalidOperationException()), LogLevel.Trace, MessageOnly());

        Assert.That(Task.Run(sink.Dispose).Wait(_patience), Is.True);
    }

    [TestCase(true)]
    [TestCase(false)]
    public void Dispose_AfterTheCallerClosedTheStream_Returns(bool leaveOpen)
    {
        BufferedStream stream = new(new MemoryStream());
        StreamSink sink = new(stream, LogLevel.Trace, MessageOnly(), leaveOpen);

        stream.Dispose();
        sink.Write(new LogEvent(LogLevel.Information, "line", "", "", 0));

        Assert.That(Task.Run(sink.Dispose).Wait(_patience), Is.True);
    }

    // Formats a line past the size that flushes the buffer, because it would be written before the queue is checked again.
    [Test]
    public void Dispose_TimedOutWhileALargeLineIsFormatted_WritesNothing()
    {
        using ManualResetEventSlim release = new();
        using SignalingStream stream = new();

        string format(in LogEvent logEvent)
        {
            _ = release.Wait(_patience);
            return new string('x', 100_000);
        }

        StreamSink sink = new(stream, LogLevel.Trace, new StreamSinkOptions { Formatter = format, DisposeTimeout = TimeSpan.Zero });

        sink.Write(new LogEvent(LogLevel.Information, "line", "", "", 0));
        sink.Dispose();
        release.Set();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(stream.Closed.Wait(_patience), Is.True);
            Assert.That(stream.ToArray(), Is.Empty);
        }
    }

    [Test]
    public void Dispose_TimedOutWithLeaveOpen_DoesNotFlushTheStream()
    {
        using ManualResetEventSlim entered = new();
        using ManualResetEventSlim release = new();
        using SignalingStream stream = new();

        Thread? writer = null;

        string format(in LogEvent logEvent)
        {
            writer = Thread.CurrentThread;
            entered.Set();
            _ = release.Wait(_patience);

            return logEvent.Message;
        }

        StreamSink sink = new(stream, LogLevel.Trace, new StreamSinkOptions { Formatter = format, DisposeTimeout = TimeSpan.Zero }, leaveOpen: true);

        sink.Write(new LogEvent(LogLevel.Information, "line", "", "", 0));
        Assert.That(entered.Wait(_patience), Is.True);

        sink.Dispose();
        release.Set();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(writer!.Join(_patience), Is.True);
            Assert.That(stream.Flushed.IsSet, Is.False);
            Assert.That(stream.ToArray(), Is.Empty);
            Assert.That(stream.CanWrite, Is.True);
        }
    }

    [Test]
    public void Construct_WithANullStream_Throws()
    {
        Assert.That(
            static () => new StreamSink(null!, LogLevel.Information),
            Throws.InstanceOf<ArgumentNullException>().With.Property("ParamName").EqualTo("stream"));
    }

    [Test]
    public void Construct_WithAStreamThatCantWrite_Throws()
    {
        using MemoryStream stream = new([], writable: false);

        Assert.That(
            () => new StreamSink(stream, LogLevel.Information),
            Throws.InstanceOf<ArgumentException>().With.Property("ParamName").EqualTo("stream"));
    }

    [Test]
    public void Construct_WithSeveralBadArguments_ThrowsForTheStream()
    {
        using MemoryStream stream = new([], writable: false);
        StreamSinkOptions options = new() { QueueCapacity = 0, DisposeTimeout = TimeSpan.FromMilliseconds(-2) };

        using (Assert.EnterMultipleScope())
        {
            Assert.That(
                () => new StreamSink(null!, LogLevel.Information, options),
                Throws.InstanceOf<ArgumentNullException>().With.Property("ParamName").EqualTo("stream"));

            Assert.That(
                () => new StreamSink(stream, LogLevel.Information, options),
                Throws.InstanceOf<ArgumentException>().With.Property("ParamName").EqualTo("stream"));

            Assert.That(stream.CanRead, Is.True);
        }
    }

    [TestCase(0)]
    [TestCase(-1)]
    public void Construct_WithAQueueCapacityBelowOne_Throws(int queueCapacity)
    {
        using MemoryStream stream = new();
        StreamSinkOptions options = new() { QueueCapacity = queueCapacity };

        using (Assert.EnterMultipleScope())
        {
            Assert.That(
                () => new StreamSink(stream, LogLevel.Information, options),
                Throws.InstanceOf<ArgumentOutOfRangeException>().With.Property("ParamName").EqualTo("options.QueueCapacity"));

            Assert.That(stream.CanWrite, Is.True);
        }
    }

    [Test]
    public void Construct_WithANegativeDisposeTimeoutThatIsntInfinite_Throws()
    {
        using MemoryStream stream = new();
        StreamSinkOptions options = new() { DisposeTimeout = TimeSpan.FromMilliseconds(-2) };

        Assert.That(
            () => new StreamSink(stream, LogLevel.Information, options),
            Throws.InstanceOf<ArgumentOutOfRangeException>().With.Property("ParamName").EqualTo("options.DisposeTimeout"));
    }

    // Waits for every queued line on dispose, so a busy machine can't make the sink drop lines a test checks.
    private static StreamSinkOptions MessageOnly()
    {
        return new() { Formatter = static (in logEvent) => logEvent.Message, DisposeTimeout = Timeout.InfiniteTimeSpan };
    }

    private static string ReadText(MemoryStream stream)
    {
        return Encoding.UTF8.GetString(stream.ToArray());
    }
}

// Throws for every member that seeks or reads, and adds its name to `UnexpectedCalls`.
file sealed class AppendOnlyStream(bool canSeek) : Stream
{
    public override bool CanRead => true;

    public override bool CanSeek => canSeek;

    public override bool CanWrite => true;

    public MemoryStream Content { get; } = new();

    public override long Length => throw Unexpected();

    public override long Position
    {
        get => throw Unexpected();
        set => throw Unexpected();
    }

    public ConcurrentQueue<string> UnexpectedCalls { get; } = new();

    public override void Flush() { }

    public override int Read(byte[] buffer, int offset, int count)
    {
        throw Unexpected();
    }

    public override long Seek(long offset, SeekOrigin origin)
    {
        throw Unexpected();
    }

    public override void SetLength(long value)
    {
        throw Unexpected();
    }

    public override void Write(byte[] buffer, int offset, int count)
    {
        Content.Write(buffer, offset, count);
    }

    private NotSupportedException Unexpected([CallerMemberName] string member = "")
    {
        UnexpectedCalls.Enqueue(member);
        return new();
    }
}

file sealed class SignalingStream : MemoryStream
{
    public ManualResetEventSlim Closed { get; } = new();

    public ManualResetEventSlim Flushed { get; } = new();

    public override void Flush()
    {
        Flushed.Set();
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        Closed.Set();
    }
}
