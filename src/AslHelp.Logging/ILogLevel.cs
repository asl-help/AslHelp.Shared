namespace AslHelp.Logging;

/// <summary>
///     Defines a marker type for a level, which a <see cref="LogInterpolatedStringHandler{TLevel}"/> reads its level
///     from.
/// </summary>
/// <remarks>
///     <para>
///         The compiler creates the handler of <c>logger.LogDebug($"...")</c> before <c>LogDebug</c> runs, and the handler
///         decides at that point whether to build the message. <c>LogDebug</c> has no level argument to pass to it, so the
///         handler reads the level from its type argument. C# has no type argument that is a value, so each level is an
///         empty struct in <see cref="LogLevels"/>.
///     </para>
///     <para>
///         See <see href="https://learn.microsoft.com/dotnet/csharp/advanced-topics/performance/interpolated-string-handler"/>
///         for how a handler skips the message. ZLogger solves the same problem with 1 handler type for each level, such as
///         <c>ZLoggerDebugInterpolatedStringHandler</c>.
///     </para>
/// </remarks>
public interface ILogLevel
{
    /// <summary>
    ///     Gets the level of the marker.
    /// </summary>
    LogLevel Level { get; }
}
