# AslHelp.Logging

[![AslHelp.Logging on NuGet](https://img.shields.io/nuget/vpre/AslHelp.Logging?label=AslHelp.Logging)](https://www.nuget.org/packages/AslHelp.Logging)

AslHelp.Logging is a small .NET library with the logging the other AslHelp packages share. It has a `Logger` that writes to sinks, such as a file that trims itself.

## Install

```
dotnet add package AslHelp.Logging
```

## Usage

### Logging

A `Logger` writes each line to every sink that accepts its level. `FileSink` writes to a file on its own thread and trims the file when it grows past `maxLines`, so a long run never fills the disk:

```cs
using var logger = new Logger();
logger.AddSink(new FileSink("logs/run.log", LogLevel.Debug, maxLines: 10_000, linesToErase: 1_000));

logger.Log(LogLevel.Information, $"Found level {level}.");

using (logger.BeginScope(LogLevel.Debug, "Reading the player"))
{
    logger.Log(LogLevel.Debug, $"Health is {health}.");
}
```

`BeginScope` writes its header and indents every line of the same async flow by two more spaces, marked with `=>`, until it is disposed.

`Log` only builds an interpolated message when a sink writes at its level, so a trace line in a hot loop costs nothing while trace is off. A script can call `Log` and `BeginScope` through `dynamic`.

A line looks like `[2026-10-28 12:00:00.000] [info] Found level 3.`. A sink at `LogLevel.Trace` also writes the member, file and line the call is in. `FileSinkOptions` sets the formatter, the encoding, the queue size and how long `Dispose` waits. Several sinks and processes can write the same log file. To write somewhere else, implement `ILogSink` and format each line with `LogFormatter.Create`. For a format of your own, pass a `LogFormatterOptions` to `LogFormatter.Create`, or build the line from the parts in `LogFormat`.

## License

[0BSD](https://github.com/asl-help/AslHelp.Shared/blob/main/license.md)
