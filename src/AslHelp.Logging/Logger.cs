using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using System.Threading;

namespace AslHelp.Logging;

/// <summary>
///     Represents a log that writes each line to every sink that accepts its level.
/// </summary>
/// <remarks>
///     This type is thread safe.
///     A sink can write to the logger or add a sink while it writes a line.
///     An interpolated message is only built when a sink writes at its level.
/// </remarks>
public sealed class Logger : IDisposable
{
    private readonly object _lock = new();

    // Kept per async flow, so a scope only indents the lines of the code it encloses.
    private readonly AsyncLocal<int> _depth = new();

    // Linked to the scopes around it, so `EndScope` can check whether a scope is still open.
    private readonly AsyncLocal<Scope?> _innermost = new();

    // Guarded by `_lock`.
    private bool _isDisposed;

    // Volatile, because every line reads it without `_lock`. Written only under `_lock`.
    private volatile LogLevel _minimumLevel = LogLevel.Off;

    // Replaced under `_lock` instead of modified, because a line enumerates the array without the lock.
    private volatile (ILogSink Sink, LogLevel MinimumLevel)[] _sinks = [];

    /// <summary>
    ///     Adds a sink, which the logger disposes with itself.
    /// </summary>
    /// <param name="sink">The sink to add.</param>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="sink"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="ObjectDisposedException">
    ///     The logger is disposed.
    /// </exception>
    /// <remarks>
    ///     <see cref="ILogSink.MinimumLevel"/> is read once, when the sink is added.
    /// </remarks>
    public void AddSink(ILogSink sink)
    {
        ArgumentNullException.ThrowIfNull(sink);

        lock (_lock)
        {
            // Throws, because a disposed logger would never dispose the sink.
            ObjectDisposedException.ThrowIf(_isDisposed, this);

            (ILogSink Sink, LogLevel MinimumLevel)[] sinks = [.. _sinks, (sink, sink.MinimumLevel)];

            _sinks = sinks;
            _minimumLevel = GetMinimumLevel(sinks);
        }
    }

    /// <summary>
    ///     Determines whether any sink writes a line at the specified level.
    /// </summary>
    /// <param name="level">The level of the line.</param>
    /// <returns>
    ///     <see langword="true"/> if a sink writes at <paramref name="level"/>, or <see langword="false"/> for a level no sink
    ///     writes.
    /// </returns>
    public bool IsEnabled(LogLevel level)
    {
        return level != LogLevel.Off && level >= _minimumLevel;
    }

    /// <summary>
    ///     Writes a line to every sink that accepts its level.
    /// </summary>
    /// <param name="logEvent">The line to write.</param>
    /// <remarks>
    ///     The sinks get the line with the current async flow's open scopes added to its <see cref="LogEvent.Indent"/>.
    /// </remarks>
    public void Log(in LogEvent logEvent)
    {
        if (!IsEnabled(logEvent.Level))
        {
            return;
        }

        var indented = logEvent with { Indent = logEvent.Indent + _depth.Value };

        foreach (var (sink, minimumLevel) in _sinks)
        {
            // Skips a sink that is off, even for an undefined level above `Off`.
            if (indented.Level >= minimumLevel && minimumLevel != LogLevel.Off)
            {
                sink.Write(indented);
            }
        }
    }

    /// <summary>
    ///     Writes an interpolated message at the specified level.
    /// </summary>
    /// <param name="level">The level to write at.</param>
    /// <param name="message">The message to write.</param>
    /// <param name="memberName">The member the call is written in.</param>
    /// <param name="filePath">The source file the call is written in.</param>
    /// <param name="lineNumber">The source line the call is written on.</param>
    public void Log(
        LogLevel level,
        [InterpolatedStringHandlerArgument("", nameof(level))] ref LogInterpolatedStringHandler<LogLevels.Unspecified> message,
        [CallerMemberName] string memberName = "",
        [CallerFilePath] string filePath = "",
        [CallerLineNumber] int lineNumber = 0)
    {
        Write(level, message, memberName, filePath, lineNumber);
    }

    /// <summary>
    ///     Writes a message at the specified level.
    /// </summary>
    /// <param name="level">The level to write at.</param>
    /// <param name="message">The message to write, or <see langword="null"/> for an empty message.</param>
    /// <param name="memberName">The member the call is written in.</param>
    /// <param name="filePath">The source file the call is written in.</param>
    /// <param name="lineNumber">The source line the call is written on.</param>
    public void Log(
        LogLevel level,
        string? message,
        [CallerMemberName] string memberName = "",
        [CallerFilePath] string filePath = "",
        [CallerLineNumber] int lineNumber = 0)
    {
        if (!IsEnabled(level))
        {
            return;
        }

        Log(new LogEvent(level, message ?? "", memberName, filePath, lineNumber));
    }

    /// <summary>
    ///     Writes an interpolated message at <see cref="LogLevel.Trace"/>.
    /// </summary>
    /// <param name="message">The message to write.</param>
    /// <param name="memberName">The member the call is written in.</param>
    /// <param name="filePath">The source file the call is written in.</param>
    /// <param name="lineNumber">The source line the call is written on.</param>
    public void LogTrace(
        [InterpolatedStringHandlerArgument("")] ref LogInterpolatedStringHandler<LogLevels.Trace> message,
        [CallerMemberName] string memberName = "",
        [CallerFilePath] string filePath = "",
        [CallerLineNumber] int lineNumber = 0)
    {
        Write(LogLevel.Trace, message, memberName, filePath, lineNumber);
    }

    /// <summary>
    ///     Writes a message at <see cref="LogLevel.Trace"/>.
    /// </summary>
    /// <param name="message">The message to write, or <see langword="null"/> for an empty message.</param>
    /// <param name="memberName">The member the call is written in.</param>
    /// <param name="filePath">The source file the call is written in.</param>
    /// <param name="lineNumber">The source line the call is written on.</param>
    public void LogTrace(
        string? message,
        [CallerMemberName] string memberName = "",
        [CallerFilePath] string filePath = "",
        [CallerLineNumber] int lineNumber = 0)
    {
        Log(LogLevel.Trace, message, memberName, filePath, lineNumber);
    }

    /// <summary>
    ///     Writes an interpolated message at <see cref="LogLevel.Debug"/>.
    /// </summary>
    /// <param name="message">The message to write.</param>
    /// <param name="memberName">The member the call is written in.</param>
    /// <param name="filePath">The source file the call is written in.</param>
    /// <param name="lineNumber">The source line the call is written on.</param>
    public void LogDebug(
        [InterpolatedStringHandlerArgument("")] ref LogInterpolatedStringHandler<LogLevels.Debug> message,
        [CallerMemberName] string memberName = "",
        [CallerFilePath] string filePath = "",
        [CallerLineNumber] int lineNumber = 0)
    {
        Write(LogLevel.Debug, message, memberName, filePath, lineNumber);
    }

    /// <summary>
    ///     Writes a message at <see cref="LogLevel.Debug"/>.
    /// </summary>
    /// <param name="message">The message to write, or <see langword="null"/> for an empty message.</param>
    /// <param name="memberName">The member the call is written in.</param>
    /// <param name="filePath">The source file the call is written in.</param>
    /// <param name="lineNumber">The source line the call is written on.</param>
    public void LogDebug(
        string? message,
        [CallerMemberName] string memberName = "",
        [CallerFilePath] string filePath = "",
        [CallerLineNumber] int lineNumber = 0)
    {
        Log(LogLevel.Debug, message, memberName, filePath, lineNumber);
    }

    /// <summary>
    ///     Writes an interpolated message at <see cref="LogLevel.Information"/>.
    /// </summary>
    /// <param name="message">The message to write.</param>
    /// <param name="memberName">The member the call is written in.</param>
    /// <param name="filePath">The source file the call is written in.</param>
    /// <param name="lineNumber">The source line the call is written on.</param>
    public void LogInformation(
        [InterpolatedStringHandlerArgument("")] ref LogInterpolatedStringHandler<LogLevels.Information> message,
        [CallerMemberName] string memberName = "",
        [CallerFilePath] string filePath = "",
        [CallerLineNumber] int lineNumber = 0)
    {
        Write(LogLevel.Information, message, memberName, filePath, lineNumber);
    }

    /// <summary>
    ///     Writes a message at <see cref="LogLevel.Information"/>.
    /// </summary>
    /// <param name="message">The message to write, or <see langword="null"/> for an empty message.</param>
    /// <param name="memberName">The member the call is written in.</param>
    /// <param name="filePath">The source file the call is written in.</param>
    /// <param name="lineNumber">The source line the call is written on.</param>
    public void LogInformation(
        string? message,
        [CallerMemberName] string memberName = "",
        [CallerFilePath] string filePath = "",
        [CallerLineNumber] int lineNumber = 0)
    {
        Log(LogLevel.Information, message, memberName, filePath, lineNumber);
    }

    /// <summary>
    ///     Writes an interpolated message at <see cref="LogLevel.Warning"/>.
    /// </summary>
    /// <param name="message">The message to write.</param>
    /// <param name="memberName">The member the call is written in.</param>
    /// <param name="filePath">The source file the call is written in.</param>
    /// <param name="lineNumber">The source line the call is written on.</param>
    public void LogWarning(
        [InterpolatedStringHandlerArgument("")] ref LogInterpolatedStringHandler<LogLevels.Warning> message,
        [CallerMemberName] string memberName = "",
        [CallerFilePath] string filePath = "",
        [CallerLineNumber] int lineNumber = 0)
    {
        Write(LogLevel.Warning, message, memberName, filePath, lineNumber);
    }

    /// <summary>
    ///     Writes a message at <see cref="LogLevel.Warning"/>.
    /// </summary>
    /// <param name="message">The message to write, or <see langword="null"/> for an empty message.</param>
    /// <param name="memberName">The member the call is written in.</param>
    /// <param name="filePath">The source file the call is written in.</param>
    /// <param name="lineNumber">The source line the call is written on.</param>
    public void LogWarning(
        string? message,
        [CallerMemberName] string memberName = "",
        [CallerFilePath] string filePath = "",
        [CallerLineNumber] int lineNumber = 0)
    {
        Log(LogLevel.Warning, message, memberName, filePath, lineNumber);
    }

    /// <summary>
    ///     Writes an interpolated message at <see cref="LogLevel.Error"/>.
    /// </summary>
    /// <param name="message">The message to write.</param>
    /// <param name="memberName">The member the call is written in.</param>
    /// <param name="filePath">The source file the call is written in.</param>
    /// <param name="lineNumber">The source line the call is written on.</param>
    public void LogError(
        [InterpolatedStringHandlerArgument("")] ref LogInterpolatedStringHandler<LogLevels.Error> message,
        [CallerMemberName] string memberName = "",
        [CallerFilePath] string filePath = "",
        [CallerLineNumber] int lineNumber = 0)
    {
        Write(LogLevel.Error, message, memberName, filePath, lineNumber);
    }

    /// <summary>
    ///     Writes a message at <see cref="LogLevel.Error"/>.
    /// </summary>
    /// <param name="message">The message to write, or <see langword="null"/> for an empty message.</param>
    /// <param name="memberName">The member the call is written in.</param>
    /// <param name="filePath">The source file the call is written in.</param>
    /// <param name="lineNumber">The source line the call is written on.</param>
    public void LogError(
        string? message,
        [CallerMemberName] string memberName = "",
        [CallerFilePath] string filePath = "",
        [CallerLineNumber] int lineNumber = 0)
    {
        Log(LogLevel.Error, message, memberName, filePath, lineNumber);
    }

    /// <summary>
    ///     Opens a scope that indents every line by one more step until the scope is disposed.
    /// </summary>
    /// <returns>
    ///     The scope. Disposing a closed scope does nothing.
    /// </returns>
    /// <remarks>
    ///     Only lines from the current async flow and from work started inside the scope are indented.
    ///     Dispose the scope on the flow that opened it, because that flow stays indented when another one disposes it.
    ///     Disposing a scope also closes the scopes opened inside it.
    /// </remarks>
    public IDisposable BeginScope()
    {
        Scope scope = new(this, _innermost.Value, _depth.Value);

        _innermost.Value = scope;
        _depth.Value = scope.Depth + 1;

        return scope;
    }

    /// <summary>
    ///     Writes an interpolated header at the specified level and opens a scope that indents the lines after it.
    /// </summary>
    /// <param name="level">The level to write the header at.</param>
    /// <param name="message">The header to write.</param>
    /// <param name="memberName">The member the call is written in.</param>
    /// <param name="filePath">The source file the call is written in.</param>
    /// <param name="lineNumber">The source line the call is written on.</param>
    /// <returns>
    ///     The scope, or a scope that indents nothing when no sink writes at <paramref name="level"/>.
    /// </returns>
    public IDisposable BeginScope(
        LogLevel level,
        [InterpolatedStringHandlerArgument("", nameof(level))] ref LogInterpolatedStringHandler<LogLevels.Unspecified> message,
        [CallerMemberName] string memberName = "",
        [CallerFilePath] string filePath = "",
        [CallerLineNumber] int lineNumber = 0)
    {
        if (!message.IsEnabled)
        {
            return NullScope.Instance;
        }

        Log(new LogEvent(level, message.ToStringAndClear(), memberName, filePath, lineNumber));

        return BeginScope();
    }

    /// <summary>
    ///     Writes a header at the specified level and opens a scope that indents the lines after it.
    /// </summary>
    /// <param name="level">The level to write the header at.</param>
    /// <param name="message">The header to write, or <see langword="null"/> for an empty header.</param>
    /// <param name="memberName">The member the call is written in.</param>
    /// <param name="filePath">The source file the call is written in.</param>
    /// <param name="lineNumber">The source line the call is written on.</param>
    /// <returns>
    ///     The scope, or a scope that indents nothing when no sink writes at <paramref name="level"/>.
    /// </returns>
    public IDisposable BeginScope(
        LogLevel level,
        string? message,
        [CallerMemberName] string memberName = "",
        [CallerFilePath] string filePath = "",
        [CallerLineNumber] int lineNumber = 0)
    {
        if (!IsEnabled(level))
        {
            return NullScope.Instance;
        }

        Log(new LogEvent(level, message ?? "", memberName, filePath, lineNumber));

        return BeginScope();
    }

    /// <summary>
    ///     Disposes every sink and removes it from the logger.
    /// </summary>
    /// <exception cref="AggregateException">
    ///     One or more sinks threw while they were disposed.
    /// </exception>
    /// <remarks>
    ///     Every sink is disposed, even when another one throws.
    /// </remarks>
    [SuppressMessage(
        "Design",
        "CA1031:Do not catch general exception types",
        Justification = "Every exception is collected and thrown again once every sink is disposed.")]
    public void Dispose()
    {
        (ILogSink Sink, LogLevel MinimumLevel)[] sinks;

        lock (_lock)
        {
            sinks = _sinks;

            _isDisposed = true;
            _sinks = [];
            _minimumLevel = LogLevel.Off;
        }

        List<Exception>? errors = null;

        foreach (var (sink, _) in sinks)
        {
            try
            {
                sink.Dispose();
            }
            catch (Exception e)
            {
                (errors ??= []).Add(e);
            }
        }

        if (errors is not null)
        {
            ThrowHelper.ThrowSinksFailedToDispose(errors);
        }
    }

    // Does nothing for a scope that isn't open on the current flow, because an outer scope may have closed it.
    internal void EndScope(Scope scope)
    {
        for (var open = _innermost.Value; open is not null; open = open.Outer)
        {
            if (open == scope)
            {
                _innermost.Value = scope.Outer;
                _depth.Value = scope.Depth;

                return;
            }
        }
    }

    private static LogLevel GetMinimumLevel((ILogSink Sink, LogLevel MinimumLevel)[] sinks)
    {
        var minimumLevel = LogLevel.Off;

        foreach (var (_, sinkLevel) in sinks)
        {
            if (sinkLevel < minimumLevel)
            {
                minimumLevel = sinkLevel;
            }
        }

        return minimumLevel;
    }

    private void Write<TLevel>(
        LogLevel level,
        LogInterpolatedStringHandler<TLevel> message,
        string memberName,
        string filePath,
        int lineNumber)
        where TLevel : struct, ILogLevel
    {
        // Returns here, because a disabled handler skips building the message but not the call.
        if (!message.IsEnabled)
        {
            return;
        }

        Log(new LogEvent(level, message.ToStringAndClear(), memberName, filePath, lineNumber));
    }
}

file sealed class NullScope : IDisposable
{
    public static readonly NullScope Instance = new();

    public void Dispose() { }
}

/// <summary>
///     Represents a scope, linked to the scope around it on the flow that opened it.
/// </summary>
internal sealed class Scope(
    Logger logger,
    Scope? outer,
    int depth) : IDisposable
{
    /// <summary>
    ///     Gets the flow's depth before the scope was opened.
    /// </summary>
    public int Depth { get; } = depth;

    public Scope? Outer { get; } = outer;

    public void Dispose()
    {
        logger.EndScope(this);
    }
}
