namespace AslHelp.Logging;

/// <summary>
///     Provides the parts of a line that a formatter from <c>LogFormatter.Create</c> writes.
/// </summary>
/// <remarks>
///     <c>LogFormatter.Create</c> checks the values, so an instance can be built in any order and reused.
/// </remarks>
public sealed class LogFormatterOptions
{
    /// <summary>
    ///     Gets or sets a value indicating whether each line ends with the place it was written from.
    /// </summary>
    /// <value>
    ///     <see langword="true"/> to end each line with <c>(member @ File.cs:line)</c>. The default is
    ///     <see langword="false"/>.
    /// </value>
    public bool IncludeLocation { get; init; }

    /// <summary>
    ///     Gets or sets a value indicating whether each line starts with a timestamp.
    /// </summary>
    /// <value>
    ///     <see langword="true"/> to start each line with <see cref="LogEvent.Timestamp"/> in local time, or
    ///     <see langword="false"/> for a sink that stamps its own lines. The default is <see langword="true"/>.
    /// </value>
    public bool IncludeTimestamp { get; init; } = true;

    /// <summary>
    ///     Gets or sets the number of spaces a line is indented by for each scope it was written in.
    /// </summary>
    /// <value>
    ///     The number of spaces for each scope in <see cref="LogEvent.Indent"/>. The default is 2.
    /// </value>
    public int IndentWidth { get; init; } = 2;

    /// <summary>
    ///     Gets or sets the text written after the indent of a line that was written in a scope.
    /// </summary>
    /// <value>
    ///     The text after the indent, or <see langword="null"/> or an empty string for none. The default is
    ///     <c>=&gt; </c>.
    /// </value>
    /// <remarks>
    ///     A marker shows at a glance that a line is nested, because indentation alone leaves a reader counting spaces.
    /// </remarks>
    public string? NestedMarker { get; init; } = "=> ";
}
