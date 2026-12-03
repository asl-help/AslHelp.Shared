using System.Diagnostics.CodeAnalysis;

namespace AslHelp.Logging;

/// <summary>
///     Provides the marker types of the levels, for the type argument of a <see cref="LogInterpolatedStringHandler{TLevel}"/>.
/// </summary>
/// <remarks>
///     Each marker is an empty struct, so the JIT compiles the handler once for each marker and reads the level without
///     boxing.
/// </remarks>
[SuppressMessage(
    "Design",
    "CA1034:Nested types should not be visible",
    Justification = "The markers are nested, so they read as LogLevels.Debug and stay out of the namespace.")]
[SuppressMessage(
    "Naming",
    "CA1716:Identifiers should not match keywords",
    Justification = "Each marker is named after its member of LogLevel, which has an Error member too.")]
[SuppressMessage(
    "Performance",
    "CA1815:Override equals and operator equals on value types",
    Justification = "A marker is only a type argument and is never compared.")]
public static class LogLevels
{
    /// <summary>
    ///     The marker of <see cref="LogLevel.Debug"/>.
    /// </summary>
    public readonly struct Debug : ILogLevel
    {
        /// <inheritdoc/>
        public LogLevel Level => LogLevel.Debug;
    }

    /// <summary>
    ///     The marker of <see cref="LogLevel.Error"/>.
    /// </summary>
    public readonly struct Error : ILogLevel
    {
        /// <inheritdoc/>
        public LogLevel Level => LogLevel.Error;
    }

    /// <summary>
    ///     The marker of <see cref="LogLevel.Information"/>.
    /// </summary>
    public readonly struct Information : ILogLevel
    {
        /// <inheritdoc/>
        public LogLevel Level => LogLevel.Information;
    }

    /// <summary>
    ///     The marker of <see cref="LogLevel.Trace"/>.
    /// </summary>
    public readonly struct Trace : ILogLevel
    {
        /// <inheritdoc/>
        public LogLevel Level => LogLevel.Trace;
    }

    /// <summary>
    ///     The marker of a level that the type doesn't name, for
    ///     <see cref="Logger.Log(LogLevel, ref LogInterpolatedStringHandler{Unspecified}, string, string, int)"/>.
    /// </summary>
    /// <remarks>
    ///     The method that takes the handler passes the level to its constructor. A handler built without a level reads
    ///     <see cref="LogLevel.Off"/> from this marker, so it writes nothing.
    /// </remarks>
    public readonly struct Unspecified : ILogLevel
    {
        /// <inheritdoc/>
        public LogLevel Level => LogLevel.Off;
    }

    /// <summary>
    ///     The marker of <see cref="LogLevel.Warning"/>.
    /// </summary>
    public readonly struct Warning : ILogLevel
    {
        /// <inheritdoc/>
        public LogLevel Level => LogLevel.Warning;
    }
}
