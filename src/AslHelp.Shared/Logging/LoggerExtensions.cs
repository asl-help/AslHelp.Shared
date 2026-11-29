using System;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;

namespace AslHelp.Logging;

/// <summary>
///     Provides extension methods for writing to a <see cref="Logger"/>.
/// </summary>
/// <remarks>
///     Every method records the member, file and line the call is written in.
/// </remarks>
public static class LoggerExtensions
{
    /// <summary>
    ///     Writes an interpolated message at the specified level.
    /// </summary>
    /// <param name="logger">The logger to write to.</param>
    /// <param name="level">The level to write at.</param>
    /// <param name="message">The message to write.</param>
    /// <param name="memberName">The member the call is written in.</param>
    /// <param name="filePath">The source file the call is written in.</param>
    /// <param name="lineNumber">The source line the call is written on.</param>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="logger"/> is <see langword="null"/>.
    /// </exception>
    /// <remarks>
    ///     The message is only built when a sink writes at <paramref name="level"/>, so a trace line in a hot loop costs
    ///     nothing while trace is off.
    /// </remarks>
    [SuppressMessage(
        "Design",
        "CA1062:Validate arguments of public methods",
        Justification = "The constructor of the handler takes the same logger and rejects a null one, and the compiler runs it first.")]
    public static void Log(
        this Logger logger,
        LogLevel level,
        [InterpolatedStringHandlerArgument(nameof(logger), nameof(level))] ref LogInterpolatedStringHandler message,
        [CallerMemberName] string memberName = "",
        [CallerFilePath] string filePath = "",
        [CallerLineNumber] int lineNumber = 0)
    {
        // Return early, because a disabled handler skips building the message but can't skip this call.
        if (!message.IsEnabled)
        {
            return;
        }

        logger.Log(new LogEvent(level, message.ToStringAndClear(), memberName, filePath, lineNumber));
    }

    /// <summary>
    ///     Writes a message at the specified level.
    /// </summary>
    /// <param name="logger">The logger to write to.</param>
    /// <param name="level">The level to write at.</param>
    /// <param name="message">The message to write.</param>
    /// <param name="memberName">The member the call is written in.</param>
    /// <param name="filePath">The source file the call is written in.</param>
    /// <param name="lineNumber">The source line the call is written on.</param>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="logger"/> is <see langword="null"/>.
    /// </exception>
    /// <remarks>
    ///     An interpolated message goes to the overload that takes a <see cref="LogInterpolatedStringHandler"/>, which
    ///     skips building a message no sink writes.
    /// </remarks>
    public static void Log(
        this Logger logger,
        LogLevel level,
        string message,
        [CallerMemberName] string memberName = "",
        [CallerFilePath] string filePath = "",
        [CallerLineNumber] int lineNumber = 0)
    {
        ArgumentNullException.ThrowIfNull(logger);

        if (!logger.IsEnabled(level))
        {
            return;
        }

        logger.Log(new LogEvent(level, message, memberName, filePath, lineNumber));
    }

    /// <summary>
    ///     Writes a header at the specified level and opens a scope that indents every line after it until the scope is
    ///     disposed.
    /// </summary>
    /// <param name="logger">The logger to write to.</param>
    /// <param name="level">The level to write the header at.</param>
    /// <param name="message">The header to write.</param>
    /// <param name="memberName">The member the call is written in.</param>
    /// <param name="filePath">The source file the call is written in.</param>
    /// <param name="lineNumber">The source line the call is written on.</param>
    /// <returns>
    ///     The scope, which indents nothing when no sink writes at <paramref name="level"/>.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="logger"/> is <see langword="null"/>.
    /// </exception>
    /// <remarks>
    ///     A header no sink writes opens no scope, so the lines under it aren't indented under a line that isn't there.
    /// </remarks>
    public static IDisposable BeginScope(
        this Logger logger,
        LogLevel level,
        string message,
        [CallerMemberName] string memberName = "",
        [CallerFilePath] string filePath = "",
        [CallerLineNumber] int lineNumber = 0)
    {
        ArgumentNullException.ThrowIfNull(logger);

        if (!logger.IsEnabled(level))
        {
            return NullScope.Instance;
        }

        logger.Log(new LogEvent(level, message, memberName, filePath, lineNumber));

        return logger.BeginScope();
    }
}

file sealed class NullScope : IDisposable
{
    public static readonly NullScope Instance = new();

    public void Dispose() { }
}
