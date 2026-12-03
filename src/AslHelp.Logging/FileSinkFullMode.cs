namespace AslHelp.Logging;

/// <summary>
///     Specifies what <see cref="FileSink.Write(in LogEvent)"/> does while the queue of the sink is full.
/// </summary>
public enum FileSinkFullMode
{
    /// <summary>
    ///     Drops the new event and counts it.
    /// </summary>
    DropNewest,

    /// <summary>
    ///     Waits until the queue has room.
    /// </summary>
    Wait,
}
