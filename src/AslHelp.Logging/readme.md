# AslHelp.Logging

[![AslHelp.Logging on NuGet](https://img.shields.io/nuget/vpre/AslHelp.Logging?label=AslHelp.Logging)](https://www.nuget.org/packages/AslHelp.Logging)

A small logger for .NET that writes to sinks.

- Messages that are only built when a sink writes at their level
- Scopes that indent the lines inside them
- A file sink that writes on its own thread and trims the file in place
- Log files that several sinks and processes can share
- Formats from `LogParts`, from the methods of `LogFormat` or from a delegate of your own

```
dotnet add package AslHelp.Logging --prerelease
```

## Usage

```cs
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

| Method | `LogLevel` | In a line |
| --- | --- | --- |
| `LogTrace` | `Trace` | `[trce]` |
| `LogDebug` | `Debug` | `[dbug]` |
| `LogInformation` | `Information` | `[info]` |
| `LogWarning` | `Warning` | `[warn]` |
| `LogError` | `Error` | `[fail]` |
| `Log(level, ...)` | A level picked at run time | The name of that level |

## File sink

| Parameter | What it is |
| --- | --- |
| `path` | The file to write to. |
| `minimumLevel` | The lowest level the sink writes. |
| `maxLines` | The most lines the file has before a trim. |
| `linesToErase` | How many of the oldest lines a trim erases at a time. |

```cs
var options = new FileSinkOptions
{
    FullMode = FileSinkFullMode.Wait,
    DisposeTimeout = TimeSpan.FromSeconds(5),
};

logger.AddSink(new FileSink("app.log", LogLevel.Information, maxLines: 10_000, linesToErase: 1_000, options));
```

| Option | Default | What it does |
| --- | --- | --- |
| `DisposeTimeout` | 2 seconds | How long `Dispose` waits for the queued lines to reach the file. |
| `Encoding` | UTF-8 without a BOM | The encoding of the file. |
| `Formatter` | `LogFormatter.Create(minimumLevel)` | Turns each event into the line the sink writes. |
| `FullMode` | `DropNewest` | What a write does while the queue is full. `DropNewest` drops the new event. `Wait` waits for room. |
| `LockTimeout` | 5 seconds | How long the sink waits for the lock that the writers of the file share. |
| `QueueCapacity` | 8,192 | The most events in the queue. `null` removes the bound. |

## Format

```cs
using var logger = new Logger();
var options = new FileSinkOptions { Formatter = LogFormatter.Create(LogParts.Level | LogParts.Location) };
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

| `LogParts` | What it adds |
| --- | --- |
| `None` | Nothing, only the message. |
| `Timestamp` | `[2026-12-03 07:30:49.062]` in local time, at the start. |
| `Level` | `[info]`, after the timestamp. |
| `Location` | `(member @ File.cs:line)`, after the message. |

```cs
var options = new FileSinkOptions { Formatter = (in LogEvent e) => $"[game] {e.Message}" };
logger.AddSink(new FileSink("app.log", LogLevel.Debug, maxLines: 10_000, linesToErase: 1_000, options));

logger.LogWarning("Low health.");
```

```
[game] Low health.
```

```cs
var e = new LogEvent(LogLevel.Warning, "Low health.", "", "", 0);
var sb = new StringBuilder();

LogFormat.AppendLevel(sb, e);
LogFormat.AppendMessage(sb, e);

Console.WriteLine(sb.ToString());
```

```
[warn] Low health.
```

| `LogFormat` method | What it appends |
| --- | --- |
| `AppendTimestamp` | `[yyyy-MM-dd HH:mm:ss.fff] ` in local time. |
| `AppendLevel` | `[info] `, the short name of the level. |
| `AppendIndent` | The spaces and the marker of a line in a scope, by the width and the marker you pass. |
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
