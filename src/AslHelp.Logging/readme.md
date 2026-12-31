# AslHelp.Logging

[![AslHelp.Logging on NuGet](https://img.shields.io/nuget/vpre/AslHelp.Logging?label=AslHelp.Logging)](https://www.nuget.org/packages/AslHelp.Logging)

A small logger for .NET that writes to sinks.

- Messages are only built when a sink writes at the given [level](#levels)
- Scopes indent the lines inside them and can be nested
- The [stream sink](#streamsink) writes to any stream on its own thread
- The [file sink](#filesink) writes on its own thread and trims the oldest lines
- Several sinks and processes can write to the same file

```
dotnet add package AslHelp.Logging --prerelease
```

## Usage

```cs
using AslHelp.Logging;

using var logger = new Logger();
logger.AddSink(new FileSink("app.log", LogLevel.Debug, maxLines: 10_000, linesToErase: 1_000));

string map = "Canyon";
logger.LogInformation($"Loaded {map}.");

using (logger.BeginScope(LogLevel.Information, "Loading the player"))
{
    int health = 100;
    logger.LogDebug($"Health: {health}");
}
```

```
[2026-12-03 07:30:49.062] [info] Loaded Canyon.
[2026-12-03 07:30:49.068] [info] Loading the player
[2026-12-03 07:30:49.072] [dbug]   => Health: 100
```

## Levels

| `Logger` method | `LogLevel` | Output |
| --- | --- | --- |
| `LogTrace` | `Trace` | `[trce]` |
| `LogDebug` | `Debug` | `[dbug]` |
| `LogInformation` | `Information` | `[info]` |
| `LogWarning` | `Warning` | `[warn]` |
| `LogError` | `Error` | `[fail]` |
| `Log` | The level you pass | The short name of that level |

## `StreamSink`

```cs
using var logger = new Logger();
logger.AddSink(new StreamSink(Console.OpenStandardOutput(), LogLevel.Information, leaveOpen: true));

logger.LogInformation("Connected.");
```

```
[2026-12-03 07:31:20.040] [info] Connected.
```

| `StreamSink` parameter | Description |
| --- | --- |
| `stream` | The stream to write to, in UTF-8 without a byte order mark. |
| `minimumLevel` | The lowest level the sink writes. |
| `options` | The [`StreamSinkOptions`](#streamsinkoptions). |
| `leaveOpen` | `true` leaves the stream open when the sink is disposed. The default is `false`. |

## `FileSink`

```cs
var options = new StreamSinkOptions
{
    QueueCapacity = 50_000,
    DisposeTimeout = TimeSpan.FromSeconds(5),
};

logger.AddSink(new FileSink("app.log", LogLevel.Information, maxLines: 10_000, linesToErase: 1_000, options));
```

| `FileSink` parameter | Description |
| --- | --- |
| `path` | The file to write to, in UTF-8 without a byte order mark. |
| `minimumLevel` | The lowest level the sink writes. |
| `maxLines` | The most lines the file can have before it's trimmed. |
| `linesToErase` | How many of the oldest lines are erased at a time. |
| `options` | The [`StreamSinkOptions`](#streamsinkoptions). |

## `StreamSinkOptions`

| `StreamSinkOptions` property | Default | Description |
| --- | --- | --- |
| `DisposeTimeout` | 2 seconds | How long `Dispose` waits for the queued lines to be written. |
| `Formatter` | `LogFormatter.Create(minimumLevel)` | The [format](#format) of each line. The default writes the timestamp and the level, and at `Trace` also the location. |
| `QueueCapacity` | 8,192 | The most events in the queue. New events are dropped while it's full. `null` removes the limit. |

## Format

### `LogParts`

```cs
using var logger = new Logger();
var options = new StreamSinkOptions { Formatter = LogFormatter.Create(LogParts.Level | LogParts.Location) };
logger.AddSink(new FileSink("app.log", LogLevel.Debug, maxLines: 10_000, linesToErase: 1_000, options));

new Player(logger).Attach();

class Player(Logger logger)
{
    public void Attach()
    {
        logger.LogWarning("Low health.");
    }
}
```

```
[warn] Low health. (Attach @ Program.cs:11)
```

| `LogParts` enum | Description |
| --- | --- |
| `None` | Only the message. |
| `Timestamp` | `[2026-12-03 07:30:49.062]` in local time, at the start. |
| `Level` | `[info]`, after the timestamp. |
| `Location` | `(member @ File.cs:line)`, after the message. |

### `LogFormatter`

```cs
var options = new StreamSinkOptions { Formatter = (in LogEvent e) => $"[game] {e.Message}" };
logger.AddSink(new FileSink("app.log", LogLevel.Debug, maxLines: 10_000, linesToErase: 1_000, options));

logger.LogWarning("Low health.");
```

```
[game] Low health.
```

### `LogFormat`

```cs
var options = new StreamSinkOptions { Formatter = Format };
logger.AddSink(new FileSink("app.log", LogLevel.Debug, maxLines: 10_000, linesToErase: 1_000, options));

logger.LogWarning("Low health.");

static string Format(in LogEvent e)
{
    var sb = new StringBuilder("[game] ");

    LogFormat.AppendLevel(sb, e);
    LogFormat.AppendMessage(sb, e);

    return sb.ToString();
}
```

```
[game] [warn] Low health.
```

| `LogFormat` method | Description |
| --- | --- |
| `AppendTimestamp` | `[yyyy-MM-dd HH:mm:ss.fff] ` in local time. |
| `AppendLevel` | `[info] `, the short name of the level. |
| `AppendIndent` | The indent of a line in a scope, with the width and the marker you pass. |
| `AppendMessage` | The message, with its line breaks written as `\n` and `\r`. |
| `AppendLocation` | ` (member @ File.cs:line)`, or nothing for an event without a member. |

## Custom sink

```cs
using var logger = new Logger();
logger.AddSink(new ConsoleSink(LogLevel.Information));

logger.LogInformation("Connected.");

sealed class ConsoleSink(LogLevel minimumLevel) : ILogSink
{
    private readonly LogFormatter _format = LogFormatter.Create(minimumLevel);

    public LogLevel MinimumLevel => minimumLevel;

    public void Write(in LogEvent logEvent)
    {
        Console.WriteLine(_format(logEvent));
    }

    public void Dispose()
    {
    }
}
```

```
[2026-12-03 07:31:20.040] [info] Connected.
```

## License

[0BSD](https://github.com/asl-help/AslHelp.Shared/blob/main/license.md)
