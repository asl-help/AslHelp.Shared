using System.Diagnostics.CodeAnalysis;

namespace AslHelp.Logging;

/// <summary>
///     Provides the marker types for the levels, used as the type argument of a <see cref="LogInterpolatedStringHandler{TLevel}"/>.
/// </summary>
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
    ///     Represents the marker for <see cref="LogLevel.Trace"/>.
    /// </summary>
    public readonly struct Trace : ILogLevel
    {
        /// <inheritdoc/>
        public LogLevel Level => LogLevel.Trace;
    }

    /// <summary>
    ///     Represents the marker for <see cref="LogLevel.Debug"/>.
    /// </summary>
    public readonly struct Debug : ILogLevel
    {
        /// <inheritdoc/>
        public LogLevel Level => LogLevel.Debug;
    }

    /// <summary>
    ///     Represents the marker for <see cref="LogLevel.Information"/>.
    /// </summary>
    public readonly struct Information : ILogLevel
    {
        /// <inheritdoc/>
        public LogLevel Level => LogLevel.Information;
    }

    /// <summary>
    ///     Represents the marker for <see cref="LogLevel.Warning"/>.
    /// </summary>
    public readonly struct Warning : ILogLevel
    {
        /// <inheritdoc/>
        public LogLevel Level => LogLevel.Warning;
    }

    /// <summary>
    ///     Represents the marker for <see cref="LogLevel.Error"/>.
    /// </summary>
    public readonly struct Error : ILogLevel
    {
        /// <inheritdoc/>
        public LogLevel Level => LogLevel.Error;
    }

    /// <summary>
    ///     Represents the marker for a level that is passed as an argument.
    /// </summary>
    /// <remarks>
    ///     A handler created without that argument never builds its message.
    /// </remarks>
    public readonly struct Unspecified : ILogLevel
    {
        /// <inheritdoc/>
        public LogLevel Level => LogLevel.Off;
    }
}
