using System;
using System.Text;

namespace AslHelp.Logging;

/// <summary>
///     Represents a method that renders a <see cref="LogEvent"/> into the line a sink writes.
/// </summary>
/// <param name="logEvent">The event to render.</param>
/// <returns>
///     The rendered line.
/// </returns>
public delegate string LogFormatter(in LogEvent logEvent);

/// <summary>
///     Provides extension members for <see cref="LogFormatter"/>.
/// </summary>
public static class LogFormatterExtensions
{
    extension(LogFormatter)
    {
        /// <summary>
        ///     Returns the formatter for a sink that writes at the specified level and above.
        /// </summary>
        /// <param name="minimumLevel">The lowest level the sink writes.</param>
        /// <param name="includeTimestamp">
        ///     <see langword="true"/> to start each line with a timestamp, or <see langword="false"/> for a sink that
        ///     stamps its own lines.
        /// </param>
        /// <returns>
        ///     A formatter that renders <c>[timestamp] [level] message</c>, without the timestamp when
        ///     <paramref name="includeTimestamp"/> is <see langword="false"/>.
        /// </returns>
        /// <remarks>
        ///     At <see cref="LogLevel.Trace"/>, the formatter adds <c>(member @ File.cs:line)</c>, where the line was
        ///     written, because the location is only worth the width while someone reads every step. Every other part
        ///     has the defaults of <see cref="LogFormatterOptions"/>.
        /// </remarks>
        public static LogFormatter Create(LogLevel minimumLevel, bool includeTimestamp = true)
        {
            return LogFormatter.Create(new LogFormatterOptions
            {
                IncludeTimestamp = includeTimestamp,
                IncludeLocation = minimumLevel == LogLevel.Trace,
            });
        }

        /// <summary>
        ///     Returns a formatter that writes the parts that the specified options include.
        /// </summary>
        /// <param name="options">The parts of each line.</param>
        /// <returns>
        ///     A formatter that renders <c>[timestamp] [level] indent message (location)</c>, with the timestamp and the
        ///     location only when <paramref name="options"/> includes them.
        /// </returns>
        /// <exception cref="ArgumentNullException">
        ///     <paramref name="options"/> is <see langword="null"/>.
        /// </exception>
        /// <exception cref="ArgumentOutOfRangeException">
        ///     <see cref="LogFormatterOptions.IndentWidth"/> is negative.
        /// </exception>
        /// <remarks>
        ///     The formatter writes each part with the matching method of <see cref="LogFormat"/>. It reads the options
        ///     once, here. Each call allocates only the line it returns.
        /// </remarks>
        public static LogFormatter Create(LogFormatterOptions options)
        {
            ArgumentNullException.ThrowIfNull(options);
            ArgumentOutOfRangeException.ThrowIfLessThan(options.IndentWidth, 0, $"{nameof(options)}.{nameof(LogFormatterOptions.IndentWidth)}");

            return new OptionsFormatter(options.IncludeTimestamp, options.IncludeLocation, options.IndentWidth, options.NestedMarker).Format;
        }
    }
}

file sealed class OptionsFormatter(
    bool includeTimestamp,
    bool includeLocation,
    int indentWidth,
    string? nestedMarker)
{
    // A builder that grew past this many characters isn't kept for the next line.
    private const int MaxCachedCapacity = 1024;

    // Keeps one builder per thread for the next line, because a sink formats every line on the same thread. No code
    // of the caller's runs while a line is built, so a line never needs a second builder.
    [ThreadStatic]
    private static StringBuilder? _cachedBuilder;

    public string Format(in LogEvent logEvent)
    {
        var sb = (_cachedBuilder ??= new(256)).Clear();

        if (includeTimestamp)
        {
            LogFormat.AppendTimestamp(sb, logEvent);
        }

        LogFormat.AppendLevel(sb, logEvent);
        LogFormat.AppendIndent(sb, logEvent, indentWidth, nestedMarker);
        LogFormat.AppendMessage(sb, logEvent);

        if (includeLocation)
        {
            LogFormat.AppendLocation(sb, logEvent);
        }

        string line = sb.ToString();

        if (sb.Capacity > MaxCachedCapacity)
        {
            _cachedBuilder = null;
        }

        return line;
    }
}
