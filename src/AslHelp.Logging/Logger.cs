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
///     This type is thread safe. Writing a line takes no lock, so a sink can write to the logger or add a sink while it
///     writes. The logger owns its sinks and disposes them with itself.
/// </remarks>
public sealed class Logger : IDisposable
{
    private readonly object _lock = new();

    // The number of open scopes of the current async flow, so a scope indents only the lines of the code it encloses.
    private readonly AsyncLocal<int> _depth = new();

    // The innermost open scope of the current async flow, linked to the scopes around it, so a scope only closes while
    // it's still open on the flow that disposes it.
    private readonly AsyncLocal<Scope?> _innermost = new();

    // Written only under `_lock`.
    private bool _isDisposed;

    // Read without the lock on every line, so it's volatile. Written only under `_lock`.
    private volatile LogLevel _minimumLevel = LogLevel.Off;

    // Replaced, never changed, so a line enumerates a snapshot while a sink is added. Each sink keeps the minimum level
    // it had when it was added, so a line reads it from the array and not through the interface. Written only under
    // `_lock`.
    private volatile (ILogSink Sink, LogLevel MinimumLevel)[] _sinks = [];

    /// <summary>
    ///     Adds a sink that the logger owns and disposes with itself.
    /// </summary>
    /// <param name="sink">The sink to add.</param>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="sink"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="ObjectDisposedException">
    ///     The logger is disposed.
    /// </exception>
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
    ///     Opens a scope that indents every line by one more level until it is disposed.
    /// </summary>
    /// <returns>
    ///     The scope. Disposing it a second time does nothing.
    /// </returns>
    /// <remarks>
    ///     <para>
    ///         The depth belongs to the current async flow, so a line another thread writes while the scope is open
    ///         isn't indented. Work that is started inside the scope starts at the depth of the scope. Dispose the
    ///         scope on the flow that opened it, because disposing it on another flow only closes it there.
    ///     </para>
    ///     <para>
    ///         Disposing a scope also closes the scopes opened inside it, and disposing a scope that an outer scope
    ///         already closed does nothing, even after newer scopes were opened. That way scopes disposed out of order
    ///         never leave the lines after them indented and never close a scope they don't enclose.
    ///     </para>
    /// </remarks>
    public IDisposable BeginScope()
    {
        Scope scope = new(this, _innermost.Value, _depth.Value);

        _innermost.Value = scope;
        _depth.Value = scope.Depth + 1;

        return scope;
    }

    /// <summary>
    ///     Writes a header at the specified level and opens a scope that indents every line after it until the scope is
    ///     disposed.
    /// </summary>
    /// <param name="level">The level to write the header at.</param>
    /// <param name="message">The header to write, or <see langword="null"/> for an empty header.</param>
    /// <param name="memberName">The member the call is written in.</param>
    /// <param name="filePath">The source file the call is written in.</param>
    /// <param name="lineNumber">The source line the call is written on.</param>
    /// <returns>
    ///     The scope, which indents nothing when no sink writes at <paramref name="level"/>.
    /// </returns>
    /// <remarks>
    ///     When no sink writes the header, no scope is opened, so the lines after it aren't indented under a line that
    ///     isn't there.
    /// </remarks>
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
    ///     Writes an interpolated header at the specified level and opens a scope that indents every line after it
    ///     until the scope is disposed.
    /// </summary>
    /// <param name="level">The level to write the header at.</param>
    /// <param name="message">The header to write.</param>
    /// <param name="memberName">The member the call is written in.</param>
    /// <param name="filePath">The source file the call is written in.</param>
    /// <param name="lineNumber">The source line the call is written on.</param>
    /// <returns>
    ///     The scope, which indents nothing when no sink writes at <paramref name="level"/>.
    /// </returns>
    /// <remarks>
    ///     The header is only built when a sink writes at <paramref name="level"/>. When no sink writes it, no scope is
    ///     opened, so the lines after it aren't indented under a line that isn't there.
    /// </remarks>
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
    ///     Disposes every sink and removes it from the logger.
    /// </summary>
    /// <exception cref="AggregateException">
    ///     One or more sinks threw while they were disposed.
    /// </exception>
    /// <remarks>
    ///     Every sink is disposed, even after another one throws. The sinks are disposed outside the lock, so a sink
    ///     that waits for its file doesn't hold up a line written meanwhile.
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

    /// <summary>
    ///     Determines whether any sink writes a line at the specified level.
    /// </summary>
    /// <param name="level">The level of the line.</param>
    /// <returns>
    ///     <see langword="true"/> if a sink writes a line at <paramref name="level"/>; otherwise,
    ///     <see langword="false"/>.
    /// </returns>
    /// <remarks>
    ///     A caller checks this before it builds a line. It reads a threshold that <see cref="AddSink"/> keeps up to
    ///     date instead of enumerating the sinks, because it runs once per line.
    /// </remarks>
    public bool IsEnabled(LogLevel level)
    {
        return level != LogLevel.Off && level >= _minimumLevel;
    }

    /// <summary>
    ///     Writes a line to every sink that accepts its level.
    /// </summary>
    /// <param name="logEvent">The line to write.</param>
    /// <remarks>
    ///     The sinks get the line with the number of scopes that are open in the current async flow added to
    ///     <see cref="LogEvent.Indent"/>.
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
            // A sink that is off takes no line, not even one of an undefined level above `Off`.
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
    /// <remarks>
    ///     The message is only built when a sink writes at <paramref name="level"/>, so a trace line in a hot loop costs
    ///     nothing while trace is off.
    /// </remarks>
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
    /// <remarks>
    ///     An interpolated message goes to the overload that takes a <see cref="LogInterpolatedStringHandler{TLevel}"/>,
    ///     which skips building a message that no sink writes.
    /// </remarks>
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
    ///     Writes an interpolated message at <see cref="LogLevel.Debug"/>.
    /// </summary>
    /// <param name="message">The message to write.</param>
    /// <param name="memberName">The member the call is written in.</param>
    /// <param name="filePath">The source file the call is written in.</param>
    /// <param name="lineNumber">The source line the call is written on.</param>
    /// <remarks>
    ///     The message is only built when a sink writes at <see cref="LogLevel.Debug"/>.
    /// </remarks>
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
    /// <remarks>
    ///     An interpolated message goes to the overload that takes a <see cref="LogInterpolatedStringHandler{TLevel}"/>,
    ///     which skips building a message that no sink writes.
    /// </remarks>
    public void LogDebug(
        string? message,
        [CallerMemberName] string memberName = "",
        [CallerFilePath] string filePath = "",
        [CallerLineNumber] int lineNumber = 0)
    {
        Log(LogLevel.Debug, message, memberName, filePath, lineNumber);
    }

    /// <summary>
    ///     Writes an interpolated message at <see cref="LogLevel.Error"/>.
    /// </summary>
    /// <param name="message">The message to write.</param>
    /// <param name="memberName">The member the call is written in.</param>
    /// <param name="filePath">The source file the call is written in.</param>
    /// <param name="lineNumber">The source line the call is written on.</param>
    /// <remarks>
    ///     The message is only built when a sink writes at <see cref="LogLevel.Error"/>.
    /// </remarks>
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
    /// <remarks>
    ///     An interpolated message goes to the overload that takes a <see cref="LogInterpolatedStringHandler{TLevel}"/>,
    ///     which skips building a message that no sink writes.
    /// </remarks>
    public void LogError(
        string? message,
        [CallerMemberName] string memberName = "",
        [CallerFilePath] string filePath = "",
        [CallerLineNumber] int lineNumber = 0)
    {
        Log(LogLevel.Error, message, memberName, filePath, lineNumber);
    }

    /// <summary>
    ///     Writes an interpolated message at <see cref="LogLevel.Information"/>.
    /// </summary>
    /// <param name="message">The message to write.</param>
    /// <param name="memberName">The member the call is written in.</param>
    /// <param name="filePath">The source file the call is written in.</param>
    /// <param name="lineNumber">The source line the call is written on.</param>
    /// <remarks>
    ///     The message is only built when a sink writes at <see cref="LogLevel.Information"/>.
    /// </remarks>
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
    /// <remarks>
    ///     An interpolated message goes to the overload that takes a <see cref="LogInterpolatedStringHandler{TLevel}"/>,
    ///     which skips building a message that no sink writes.
    /// </remarks>
    public void LogInformation(
        string? message,
        [CallerMemberName] string memberName = "",
        [CallerFilePath] string filePath = "",
        [CallerLineNumber] int lineNumber = 0)
    {
        Log(LogLevel.Information, message, memberName, filePath, lineNumber);
    }

    /// <summary>
    ///     Writes an interpolated message at <see cref="LogLevel.Trace"/>.
    /// </summary>
    /// <param name="message">The message to write.</param>
    /// <param name="memberName">The member the call is written in.</param>
    /// <param name="filePath">The source file the call is written in.</param>
    /// <param name="lineNumber">The source line the call is written on.</param>
    /// <remarks>
    ///     The message is only built when a sink writes at <see cref="LogLevel.Trace"/>.
    /// </remarks>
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
    /// <remarks>
    ///     An interpolated message goes to the overload that takes a <see cref="LogInterpolatedStringHandler{TLevel}"/>,
    ///     which skips building a message that no sink writes.
    /// </remarks>
    public void LogTrace(
        string? message,
        [CallerMemberName] string memberName = "",
        [CallerFilePath] string filePath = "",
        [CallerLineNumber] int lineNumber = 0)
    {
        Log(LogLevel.Trace, message, memberName, filePath, lineNumber);
    }

    /// <summary>
    ///     Writes an interpolated message at <see cref="LogLevel.Warning"/>.
    /// </summary>
    /// <param name="message">The message to write.</param>
    /// <param name="memberName">The member the call is written in.</param>
    /// <param name="filePath">The source file the call is written in.</param>
    /// <param name="lineNumber">The source line the call is written on.</param>
    /// <remarks>
    ///     The message is only built when a sink writes at <see cref="LogLevel.Warning"/>.
    /// </remarks>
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
    /// <remarks>
    ///     An interpolated message goes to the overload that takes a <see cref="LogInterpolatedStringHandler{TLevel}"/>,
    ///     which skips building a message that no sink writes.
    /// </remarks>
    public void LogWarning(
        string? message,
        [CallerMemberName] string memberName = "",
        [CallerFilePath] string filePath = "",
        [CallerLineNumber] int lineNumber = 0)
    {
        Log(LogLevel.Warning, message, memberName, filePath, lineNumber);
    }

    // Closes the scope and every scope inside it, but only while the scope is still open on the current flow. A scope
    // that an outer scope already closed, or that was opened on another flow, isn't on the chain, so nothing changes.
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
        // Return early, because a disabled handler skips building the message but can't skip the call.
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
///     An open scope, linked to the scope around it on the flow that opened it.
/// </summary>
internal sealed class Scope(
    Logger logger,
    Scope? outer,
    int depth) : IDisposable
{
    /// <summary>
    ///     The depth of the flow before the scope was opened.
    /// </summary>
    public int Depth { get; } = depth;

    public Scope? Outer { get; } = outer;

    public void Dispose()
    {
        logger.EndScope(this);
    }
}
