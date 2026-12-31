using NUnit.Framework;
using System;
using System.IO;
using System.Text;
using System.Threading;

namespace AslHelp.Logging.Tests;

[TestFixture]
public class StreamSinkTests
{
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
    public void MinimumLevel_OfAFileSink_IsTheLevelOfTheConstructor()
    {
        using StreamSink sink = new FileSink("unused.log", LogLevel.Warning, maxLines: 4096, linesToErase: 512, options: null, _ => new MemoryStream());

        Assert.That(sink.MinimumLevel, Is.EqualTo(LogLevel.Warning));
    }

    [Test]
    public void Dispose_OfAFileSink_WritesTheQueuedLines()
    {
        StreamSinkOptions options = new() { Formatter = static (in logEvent) => logEvent.Message, DisposeTimeout = Timeout.InfiniteTimeSpan };
        MemoryStream stream = new();

        using (StreamSink sink = new FileSink("unused.log", LogLevel.Trace, maxLines: 4096, linesToErase: 512, options, _ => stream))
        {
            sink.Write(new LogEvent(LogLevel.Information, "first", "", "", 0));
            sink.Write(new LogEvent(LogLevel.Information, "second", "", "", 0));
        }

        Assert.That(Encoding.UTF8.GetString(stream.ToArray()), Is.EqualTo($"first{Environment.NewLine}second{Environment.NewLine}"));
    }
}
