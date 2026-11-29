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
    // The number of spaces a line is indented by for each scope it was written in.
    private const int IndentWidth = 2;

    // A builder that grew past this many characters isn't kept for the next line.
    private const int MaxCachedCapacity = 1024;

    // Marks a nested line, because indentation alone leaves a reader counting spaces.
    private const string Nested = "=> ";

    // Ends the folders of a caller's file path, which can come from a build on any system.
    private static readonly char[] _directorySeparators = ['/', '\\'];

    private static readonly char[] _lineBreaks = ['\r', '\n'];

    // Keeps one builder per thread for the next line, because a sink formats every line on the same thread. No code
    // of the caller's runs while a line is built, so a line never needs a second builder.
    [ThreadStatic]
    private static StringBuilder? _cachedBuilder;

    extension(LogFormatter)
    {
        /// <summary>
        ///     Returns the formatter for a sink that writes at the specified level and above.
        /// </summary>
        /// <param name="minimumLevel">The lowest level the sink writes.</param>
        /// <param name="includeTimestamp">
        ///     <see langword="true"/> to start each line with a timestamp; <see langword="false"/> for a sink that stamps
        ///     its own lines.
        /// </param>
        /// <returns>
        ///     A formatter that renders <c>[timestamp] [level] message</c>, without the timestamp when
        ///     <paramref name="includeTimestamp"/> is <see langword="false"/>.
        /// </returns>
        /// <remarks>
        ///     At <see cref="LogLevel.Trace"/>, the formatter adds <c>(member @ File.cs:line)</c>, where the line was
        ///     written, because the location is only worth the width while someone reads every step. The timestamp is
        ///     <see cref="LogEvent.Timestamp"/> in local time. The message is indented by two spaces for each scope in
        ///     <see cref="LogEvent.Indent"/> and marked with <c>=&gt;</c> when it is nested. A line break in the message
        ///     is written as <c>\n</c> or <c>\r</c>, so one event stays one line.
        /// </remarks>
        public static LogFormatter Create(LogLevel minimumLevel, bool includeTimestamp = true)
        {
            return (minimumLevel, includeTimestamp) switch
            {
                (LogLevel.Trace, true) => FormatWithTimestampAndLocation,
                (LogLevel.Trace, false) => FormatWithLocation,
                (_, true) => FormatWithTimestamp,
                _ => FormatPlain,
            };
        }
    }

    private static string FormatWithTimestampAndLocation(in LogEvent logEvent)
    {
        var sb = RentBuilder();

        AppendTimestamp(sb, logEvent);
        AppendHeader(sb, logEvent);
        AppendLocation(sb, logEvent);

        return ToStringAndKeep(sb);
    }

    private static string FormatWithLocation(in LogEvent logEvent)
    {
        var sb = RentBuilder();

        AppendHeader(sb, logEvent);
        AppendLocation(sb, logEvent);

        return ToStringAndKeep(sb);
    }

    private static string FormatWithTimestamp(in LogEvent logEvent)
    {
        var sb = RentBuilder();

        AppendTimestamp(sb, logEvent);
        AppendHeader(sb, logEvent);

        return ToStringAndKeep(sb);
    }

    private static string FormatPlain(in LogEvent logEvent)
    {
        var sb = RentBuilder();

        AppendHeader(sb, logEvent);

        return ToStringAndKeep(sb);
    }

    private static StringBuilder RentBuilder()
    {
        return (_cachedBuilder ??= new(256)).Clear();
    }

    private static string ToStringAndKeep(StringBuilder sb)
    {
        string line = sb.ToString();

        if (sb.Capacity > MaxCachedCapacity)
        {
            _cachedBuilder = null;
        }

        return line;
    }

    // Writes `[yyyy-MM-dd HH:mm:ss.fff] ` digit by digit, because `DateTime.ToString` allocates a string per line.
    private static void AppendTimestamp(StringBuilder sb, in LogEvent logEvent)
    {
        var time = logEvent.Timestamp.ToLocalTime();

        _ = sb.Append('[');
        AppendDigits(sb, time.Year, 4).Append('-');
        AppendDigits(sb, time.Month, 2).Append('-');
        AppendDigits(sb, time.Day, 2).Append(' ');
        AppendDigits(sb, time.Hour, 2).Append(':');
        AppendDigits(sb, time.Minute, 2).Append(':');
        AppendDigits(sb, time.Second, 2).Append('.');
        AppendDigits(sb, time.Millisecond, 3).Append("] ");
    }

    // Appends the last `width` digits of a value that isn't negative, with leading zeros.
    private static StringBuilder AppendDigits(StringBuilder sb, int value, int width)
    {
        int start = sb.Length;

        _ = sb.Append('0', width);

        for (int i = start + width - 1; i >= start; i--)
        {
            sb[i] = (char)('0' + (value % 10));
            value /= 10;
        }

        return sb;
    }

    private static void AppendHeader(StringBuilder sb, in LogEvent logEvent)
    {
        _ = sb.Append('[').Append(logEvent.Level.ToShortName()).Append("] ");

        if (logEvent.Indent > 0)
        {
            _ = sb.Append(' ', logEvent.Indent * IndentWidth).Append(Nested);
        }

        AppendEscaped(sb, logEvent.Message);
    }

    // Writes a line break in the message as `\n` or `\r`, so one event is one line in a file and a trim that counts
    // lines erases whole events. A null message is written as an empty one, because a sink must not drop the line.
    private static void AppendEscaped(StringBuilder sb, string? message)
    {
        if (message is null)
        {
            return;
        }

        if (message.IndexOfAny(_lineBreaks) < 0)
        {
            _ = sb.Append(message);
            return;
        }

        foreach (char c in message)
        {
            _ = c switch
            {
                '\r' => sb.Append(@"\r"),
                '\n' => sb.Append(@"\n"),
                _ => sb.Append(c),
            };
        }
    }

    // Renders `(member @ File.cs:line)` for the library's lines and a script's alike. A host that can't map a compiled
    // action back to a source line records no line, so the file alone says where.
    private static void AppendLocation(StringBuilder sb, in LogEvent logEvent)
    {
        if (logEvent.MemberName is not { Length: > 0 })
        {
            return;
        }

        _ = sb.Append(" (").Append(logEvent.MemberName);

        if (logEvent.FilePath is { Length: > 0 } filePath)
        {
            // Takes the text after the last separator, because `Path.GetFileName` allocates, and on .NET Framework it
            // throws for a character that isn't allowed in a path.
            int nameStart = filePath.LastIndexOfAny(_directorySeparators) + 1;

            _ = sb.Append(" @ ").Append(filePath, nameStart, filePath.Length - nameStart);

            if (logEvent.LineNumber > 0)
            {
                _ = sb.Append(':').Append(logEvent.LineNumber);
            }
        }

        _ = sb.Append(')');
    }
}
