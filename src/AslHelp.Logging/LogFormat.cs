using System;
using System.Text;

namespace AslHelp.Logging;

/// <summary>
///     Provides methods that append the parts of a line, for a custom <see cref="LogFormatter"/>.
/// </summary>
public static class LogFormat
{
    // Has both separators, because a caller's file path can come from a build on any system.
    private static readonly char[] _directorySeparators = ['/', '\\'];

    private static readonly char[] _lineBreaks = ['\r', '\n'];

    /// <summary>
    ///     Appends the event's timestamp in local time as <c>[yyyy-MM-dd HH:mm:ss.fff]</c>, followed by a space.
    /// </summary>
    /// <param name="builder">The builder to append to.</param>
    /// <param name="logEvent">The event whose <see cref="LogEvent.Timestamp"/> to append.</param>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="builder"/> is <see langword="null"/>.
    /// </exception>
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
    ///     Appends the short name of the event's level in brackets, such as <c>[info]</c>, followed by a space.
    /// </summary>
    /// <param name="builder">The builder to append to.</param>
    /// <param name="logEvent">The event whose <see cref="LogEvent.Level"/> to append.</param>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="builder"/> is <see langword="null"/>.
    /// </exception>
    public static void AppendLevel(StringBuilder builder, in LogEvent logEvent)
    {
        ArgumentNullException.ThrowIfNull(builder);

        _ = builder.Append('[').Append(logEvent.Level.ToShortName()).Append("] ");
    }

    /// <summary>
    ///     Appends the indent and the marker of an event that was written in a scope, or nothing when
    ///     <see cref="LogEvent.Indent"/> is zero or less.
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
    ///     The event's indent times <paramref name="indentWidth"/> doesn't fit in an <see cref="int"/>.
    /// </exception>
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
    ///     Appends the event's message, with its line breaks written as <c>\n</c> and <c>\r</c> to keep it on one line.
    /// </summary>
    /// <param name="builder">The builder to append to.</param>
    /// <param name="logEvent">The event whose <see cref="LogEvent.Message"/> to append.</param>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="builder"/> is <see langword="null"/>.
    /// </exception>
    /// <remarks>
    ///     A <see langword="null"/> message appends nothing.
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
    ///     Appends the place the event was written from as <c>(member @ File.cs:line)</c> after a space, or nothing for an
    ///     event without a member name.
    /// </summary>
    /// <param name="builder">The builder to append to.</param>
    /// <param name="logEvent">The event whose member, file and line to append.</param>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="builder"/> is <see langword="null"/>.
    /// </exception>
    /// <remarks>
    ///     The file is left out when <see cref="LogEvent.FilePath"/> is empty, and the line number when
    ///     <see cref="LogEvent.LineNumber"/> is zero or less.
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
            // Avoids `Path.GetFileName`, because it allocates and on .NET Framework throws for an invalid character.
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
