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
        ///     Creates a formatter for a sink that writes at the specified level and above.
        /// </summary>
        /// <param name="minimumLevel">The lowest level the sink writes.</param>
        /// <param name="includeTimestamp">
        ///     <see langword="true"/> to start each line with a timestamp, or <see langword="false"/> for a sink that
        ///     adds its own.
        /// </param>
        /// <returns>
        ///     A formatter that renders <c>[timestamp] [level] indent message</c>, without the timestamp when
        ///     <paramref name="includeTimestamp"/> is <see langword="false"/>.
        /// </returns>
        /// <remarks>
        ///     When <paramref name="minimumLevel"/> is <see cref="LogLevel.Trace"/>, the formatter also writes the location, as
        ///     <c>(member @ File.cs:line)</c>.
        /// </remarks>
        public static LogFormatter Create(LogLevel minimumLevel, bool includeTimestamp = true)
        {
            var parts = LogParts.Level;

            if (includeTimestamp)
            {
                parts |= LogParts.Timestamp;
            }

            if (minimumLevel == LogLevel.Trace)
            {
                parts |= LogParts.Location;
            }

            return LogFormatter.Create(parts);
        }

        /// <summary>
        ///     Creates a formatter that writes the message and the specified parts of each line.
        /// </summary>
        /// <param name="parts">The parts to write besides the message.</param>
        /// <returns>
        ///     A formatter that renders <c>[timestamp] [level] indent message (location)</c>, with only the parts in
        ///     <paramref name="parts"/>.
        /// </returns>
        /// <remarks>
        ///     A line in a scope is indented by 2 spaces for each scope and marked with <c>=&gt; </c>.
        /// </remarks>
        public static LogFormatter Create(LogParts parts)
        {
            return new PartsFormatter(parts).Format;
        }
    }
}

file sealed class PartsFormatter(
    LogParts parts)
{
    private const int IndentWidth = 2;

    // A builder that grew past this many characters isn't kept for the next line.
    private const int MaxCachedCapacity = 1024;

    private const string NestedMarker = "=> ";

    // Never in use twice on a thread, because none of the caller's code runs while a line is built.
    [ThreadStatic]
    private static StringBuilder? _cachedBuilder;

    public string Format(in LogEvent logEvent)
    {
        var sb = (_cachedBuilder ??= new(256)).Clear();

        if ((parts & LogParts.Timestamp) != 0)
        {
            LogFormat.AppendTimestamp(sb, logEvent);
        }

        if ((parts & LogParts.Level) != 0)
        {
            LogFormat.AppendLevel(sb, logEvent);
        }

        LogFormat.AppendIndent(sb, logEvent, IndentWidth, NestedMarker);
        LogFormat.AppendMessage(sb, logEvent);

        if ((parts & LogParts.Location) != 0)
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
