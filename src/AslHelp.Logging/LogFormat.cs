using System;
using System.Text;

namespace AslHelp.Logging;

/// <summary>
///     Provides the parts of a formatted line, for a formatter of your own.
/// </summary>
/// <remarks>
///     The formatters <c>LogFormatter.Create</c> returns write <c>[timestamp] [level] indent message (location)</c>
///     from these parts. Each part appends to the builder without allocating, apart from the growth of the builder.
/// </remarks>
public static class LogFormat
{
    // Ends the folders of a caller's file path, which can come from a build on any system.
    private static readonly char[] _directorySeparators = ['/', '\\'];

    private static readonly char[] _lineBreaks = ['\r', '\n'];

    /// <summary>
    ///     Appends the time the event was written, in local time, in brackets and followed by a space.
    /// </summary>
    /// <param name="builder">The builder to append to.</param>
    /// <param name="logEvent">The event whose <see cref="LogEvent.Timestamp"/> to append.</param>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="builder"/> is <see langword="null"/>.
    /// </exception>
    /// <remarks>
    ///     The timestamp is written as <c>[yyyy-MM-dd HH:mm:ss.fff] </c>.
    /// </remarks>
    public static void AppendTimestamp(StringBuilder builder, in LogEvent logEvent)
    {
        ArgumentNullException.ThrowIfNull(builder);

        var time = logEvent.Timestamp.ToLocalTime();

        // Writes digit by digit, because `DateTime.ToString` allocates a string per line.
        _ = builder.Append('[');
        AppendDigits(builder, time.Year, 4).Append('-');
        AppendDigits(builder, time.Month, 2).Append('-');
        AppendDigits(builder, time.Day, 2).Append(' ');
        AppendDigits(builder, time.Hour, 2).Append(':');
        AppendDigits(builder, time.Minute, 2).Append(':');
        AppendDigits(builder, time.Second, 2).Append('.');
        AppendDigits(builder, time.Millisecond, 3).Append("] ");
    }

    /// <summary>
    ///     Appends the short name of the level of the event, in brackets and followed by a space.
    /// </summary>
    /// <param name="builder">The builder to append to.</param>
    /// <param name="logEvent">The event whose <see cref="LogEvent.Level"/> to append.</param>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="builder"/> is <see langword="null"/>.
    /// </exception>
    /// <remarks>
    ///     The name is the one <see cref="LogLevelExtensions.ToShortName(LogLevel)"/> returns, such as <c>[info] </c>.
    /// </remarks>
    public static void AppendLevel(StringBuilder builder, in LogEvent logEvent)
    {
        ArgumentNullException.ThrowIfNull(builder);

        _ = builder.Append('[').Append(logEvent.Level.ToShortName()).Append("] ");
    }

    /// <summary>
    ///     Appends the indent of an event that was written in a scope.
    /// </summary>
    /// <param name="builder">The builder to append to.</param>
    /// <param name="logEvent">The event whose <see cref="LogEvent.Indent"/> to append.</param>
    /// <param name="indentWidth">The number of spaces for each scope.</param>
    /// <param name="nestedMarker">The text after the spaces, or <see langword="null"/> or an empty string for none.</param>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="builder"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">
    ///     The event was written in a scope and <paramref name="indentWidth"/> is negative.
    /// </exception>
    /// <exception cref="OverflowException">
    ///     The indent of the event times <paramref name="indentWidth"/> is greater than <see cref="int.MaxValue"/>.
    /// </exception>
    /// <remarks>
    ///     An event outside of every scope, whose indent is zero or less, gets no indent and no marker.
    /// </remarks>
    public static void AppendIndent(StringBuilder builder, in LogEvent logEvent, int indentWidth, string? nestedMarker)
    {
        ArgumentNullException.ThrowIfNull(builder);

        if (logEvent.Indent <= 0)
        {
            return;
        }

        _ = builder.Append(' ', checked(logEvent.Indent * indentWidth)).Append(nestedMarker);
    }

    /// <summary>
    ///     Appends the message of the event with its line breaks escaped.
    /// </summary>
    /// <param name="builder">The builder to append to.</param>
    /// <param name="logEvent">The event whose <see cref="LogEvent.Message"/> to append.</param>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="builder"/> is <see langword="null"/>.
    /// </exception>
    /// <remarks>
    ///     A line break is written as <c>\n</c> or <c>\r</c>, so one event is one line in a file and a trim that
    ///     counts lines erases whole events. A <see langword="null"/> message appends nothing, because a sink must not
    ///     drop the line.
    /// </remarks>
    public static void AppendMessage(StringBuilder builder, in LogEvent logEvent)
    {
        ArgumentNullException.ThrowIfNull(builder);

        string? message = logEvent.Message;

        if (message is null)
        {
            return;
        }

        if (message.IndexOfAny(_lineBreaks) < 0)
        {
            _ = builder.Append(message);
            return;
        }

        foreach (char c in message)
        {
            _ = c switch
            {
                '\r' => builder.Append(@"\r"),
                '\n' => builder.Append(@"\n"),
                _ => builder.Append(c),
            };
        }
    }

    /// <summary>
    ///     Appends the place the event was written from, after a space and in parentheses.
    /// </summary>
    /// <param name="builder">The builder to append to.</param>
    /// <param name="logEvent">The event whose member, file and line to append.</param>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="builder"/> is <see langword="null"/>.
    /// </exception>
    /// <remarks>
    ///     The place is written as <c> (member @ File.cs:line)</c>, with the file name only. An event without a member
    ///     name appends nothing. A host that can't map a compiled action back to a source line records no line, so
    ///     only the file is written then.
    /// </remarks>
    public static void AppendLocation(StringBuilder builder, in LogEvent logEvent)
    {
        ArgumentNullException.ThrowIfNull(builder);

        if (logEvent.MemberName is not { Length: > 0 })
        {
            return;
        }

        _ = builder.Append(" (").Append(logEvent.MemberName);

        if (logEvent.FilePath is { Length: > 0 } filePath)
        {
            // Takes the text after the last separator, because `Path.GetFileName` allocates. On .NET Framework it also
            // throws for a character that isn't allowed in a path.
            int nameStart = filePath.LastIndexOfAny(_directorySeparators) + 1;

            _ = builder.Append(" @ ").Append(filePath, nameStart, filePath.Length - nameStart);

            if (logEvent.LineNumber > 0)
            {
                _ = builder.Append(':').Append(logEvent.LineNumber);
            }
        }

        _ = builder.Append(')');
    }

    // Appends the last `width` digits of a value that isn't negative, with leading zeros.
    private static StringBuilder AppendDigits(StringBuilder builder, int value, int width)
    {
        int start = builder.Length;

        _ = builder.Append('0', width);

        for (int i = start + width - 1; i >= start; i--)
        {
            builder[i] = (char)('0' + (value % 10));
            value /= 10;
        }

        return builder;
    }
}
