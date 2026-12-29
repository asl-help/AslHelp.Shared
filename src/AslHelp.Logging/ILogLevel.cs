namespace AslHelp.Logging;

/// <summary>
///     Defines a marker type for a level, used as the type argument of a
///     <see cref="LogInterpolatedStringHandler{TLevel}"/>.
/// </summary>
/// <remarks>
///     Implement this interface with a struct. The handler reads <see cref="Level"/> from <c>default</c>.
///     See <see href="https://learn.microsoft.com/dotnet/csharp/advanced-topics/performance/interpolated-string-handler"/>
///     for how a handler skips building a message.
/// </remarks>
public interface ILogLevel
{
    /// <summary>
    ///     Gets the marker's level.
    /// </summary>
    LogLevel Level { get; }
}
