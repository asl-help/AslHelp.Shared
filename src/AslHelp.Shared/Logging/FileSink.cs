using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace AslHelp.Logging;

/// <summary>
///     Represents a sink that appends log lines to a file.
/// </summary>
/// <remarks>
///     <para>
///         The events are queued and formatted and written on a dedicated writer thread, so a slow disk never slows down
///         the code that writes a line. The queue takes up to 8,192 events. While it's full, new events are dropped and
///         counted, and the writer writes one line with the count once it catches up. A write that fails drops its line,
///         and the writer opens the file again for the next one.
///     </para>
///     <para>
///         The file is trimmed by <c>linesToErase</c> lines from its start whenever it grows past <c>maxLines</c>, so a
///         long run never fills the disk. The trim rewrites the file in place, so it works while another process reads
///         the file.
///     </para>
/// </remarks>
public sealed partial class FileSink
    : ILogSink
{
    // A trim erases at least this fraction of the maximum, because each trim rewrites the whole file.
    private const int MinEraseFraction = 16;

    private readonly Writer _writer;

    /// <summary>
    ///     Initializes a new instance of the <see cref="FileSink"/> class.
    /// </summary>
    /// <param name="path">The file to write to. A missing directory is created.</param>
    /// <param name="minimumLevel">The lowest level to write.</param>
    /// <param name="maxLines">The number of lines the file can have before it's trimmed.</param>
    /// <param name="linesToErase">The number of lines to erase from the start of the file when it's trimmed.</param>
    /// <param name="formatter">
    ///     The formatter for each line, or <see langword="null"/> for the one <c>LogFormatter.Create</c> returns for
    ///     <paramref name="minimumLevel"/>. It runs on the writer thread. A line it throws for is written in the format of
    ///     the default formatter instead.
    /// </param>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="path"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">
    ///     <paramref name="maxLines"/> is less than one.
    ///     <para>-or-</para>
    ///     <paramref name="linesToErase"/> is less than one, or less than a sixteenth of <paramref name="maxLines"/>.
    ///     <para>-or-</para>
    ///     <paramref name="linesToErase"/> is greater than <paramref name="maxLines"/>.
    /// </exception>
    public FileSink(string path, LogLevel minimumLevel, int maxLines, int linesToErase, LogFormatter? formatter = null)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentOutOfRangeException.ThrowIfLessThan(maxLines, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(linesToErase, Math.Max(1, maxLines / MinEraseFraction));
        ArgumentOutOfRangeException.ThrowIfGreaterThan(linesToErase, maxLines);

        // Created here so an unwritable path throws at construction, not on the writer thread.
        if (System.IO.Path.GetDirectoryName(path) is { Length: > 0 } directory)
        {
            _ = Directory.CreateDirectory(directory);
        }

        Path = path;
        MinimumLevel = minimumLevel;

        var defaultFormatter = LogFormatter.Create(minimumLevel);

        _writer = new(path, maxLines, linesToErase, formatter ?? defaultFormatter, defaultFormatter);

        _ = Task.Factory.StartNew(
            _writer.Run,
            CancellationToken.None,
            TaskCreationOptions.LongRunning,
            TaskScheduler.Default);
    }

    /// <inheritdoc/>
    public LogLevel MinimumLevel { get; }

    /// <summary>
    ///     Gets the path of the file the sink writes to.
    /// </summary>
    public string Path { get; }

    /// <inheritdoc/>
    /// <remarks>
    ///     An event written after <see cref="Dispose"/> or while the queue is full is dropped.
    /// </remarks>
    public void Write(in LogEvent logEvent)
    {
        _writer.Enqueue(logEvent);
    }

    /// <summary>
    ///     Stops the writer and closes the file.
    /// </summary>
    /// <remarks>
    ///     Waits up to two seconds for the queued lines to reach the file, so a stuck disk never blocks disposal. The
    ///     lines still queued after that are dropped.
    /// </remarks>
    public void Dispose()
    {
        _writer.Stop();
    }
}
