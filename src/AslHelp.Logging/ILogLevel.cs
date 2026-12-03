namespace AslHelp.Logging;

/// <summary>
///     Defines a marker type for a level, which a <see cref="LogInterpolatedStringHandler{TLevel}"/> reads its level
///     from.
/// </summary>
/// <remarks>
///     The markers are in <see cref="LogLevels"/>.
/// </remarks>
public interface ILogLevel
{
    /// <summary>
    ///     Gets the level of the marker.
    /// </summary>
    LogLevel Level { get; }
}
