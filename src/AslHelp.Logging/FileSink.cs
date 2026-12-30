using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace AslHelp.Logging;

/// <summary>
///     Represents a sink that appends log lines to a UTF-8 file.
/// </summary>
/// <remarks>
///     <para>
///         The events are queued and formatted and written on a dedicated writer thread, so a slow disk never slows down
///         the code that writes a line. <see cref="FileSinkOptions.QueueCapacity"/> bounds the queue. A new event is
///         dropped and counted while the queue is full. A write that fails drops the lines that haven't reached the
///         file yet. A line that can't be formatted is dropped too. The writer counts each kind and writes one line
///         with the counts once it writes again.
///     </para>
///     <para>
///         The file is trimmed whenever it grows past <c>maxLines</c>. A trim erases as many multiples of
///         <c>linesToErase</c> lines from its start as it takes to get to <c>maxLines</c> or below, so a long run never
///         fills the disk. Each trim rewrites the rest of the file, so a small <c>linesToErase</c> costs a rewrite for
///         almost every line. The trim rewrites the file in place, so it works while another process reads the file.
///     </para>
///     <para>
///         Several sinks and processes can write the same file. Each burst of lines takes a named lock for the file,
///         once for the write and its trim, so no line of another sink is torn or cut while the lock is held. When a
///         burst finds the end of the file where it didn't leave it, another sink changed the file. The sink then counts
///         the lines of the file again before a trim. The lock is shared by every session. When the lock can't be
///         opened, the sink writes without it. When the lock isn't free after 5 seconds, the sink writes the burst
///         without the lock and skips the trim. A line of another sink can then be torn.
///     </para>
/// </remarks>
public sealed partial class FileSink
    : ILogSink
{
    private readonly Writer _writer;

    /// <summary>
    ///     Initializes a new instance of the <see cref="FileSink"/> class.
    /// </summary>
    /// <param name="path">
    ///     The file to write to. A relative path is resolved against the current directory once, here. A missing
    ///     directory is created.
    /// </param>
    /// <param name="minimumLevel">The lowest level to write.</param>
    /// <param name="maxLines">The number of lines the file can have before it's trimmed.</param>
    /// <param name="linesToErase">The number of lines to erase from the start of the file when it's trimmed.</param>
    /// <param name="options">The other settings of the sink, or <see langword="null"/> for the defaults.</param>
    /// <exception cref="ArgumentException">
    ///     <paramref name="path"/> is empty or isn't a valid path.
    /// </exception>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="path"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">
    ///     <paramref name="maxLines"/> is less than one.
    ///     <para>-or-</para>
    ///     <paramref name="linesToErase"/> is less than one or greater than <paramref name="maxLines"/>.
    ///     <para>-or-</para>
    ///     <see cref="FileSinkOptions.QueueCapacity"/> is less than one.
    ///     <para>-or-</para>
    ///     <see cref="FileSinkOptions.DisposeTimeout"/> is negative and isn't <see cref="Timeout.InfiniteTimeSpan"/>.
    /// </exception>
    /// <exception cref="IOException">
    ///     The file can't be opened, such as for a name with characters the file system doesn't allow.
    ///     <para>-or-</para>
    ///     The directory of the file can't be created, such as for the path of a pipe on .NET Framework.
    /// </exception>
    /// <exception cref="NotSupportedException">
    ///     <paramref name="path"/> has a colon that isn't part of a drive.
    ///     <para>-or-</para>
    ///     <paramref name="path"/> is the path of a device that can't seek, such as <c>NUL</c> or, on .NET, a pipe.
    /// </exception>
    /// <exception cref="UnauthorizedAccessException">
    ///     The file can't be read or can't be written, such as when <paramref name="path"/> is a directory or, on .NET,
    ///     a one-way pipe.
    /// </exception>
    public FileSink(string path, LogLevel minimumLevel, int maxLines, int linesToErase, FileSinkOptions? options = null)
        : this(path, minimumLevel, maxLines, linesToErase, options, OpenFile) { }

    // Takes the function that opens the file, so a test can give the writer a stream that can't seek, reads in small
    // pieces or fails a write.
    internal FileSink(string path, LogLevel minimumLevel, int maxLines, int linesToErase, FileSinkOptions? options, Func<string, Stream> openStream)
    {
        ArgumentNullException.ThrowIfNull(path);

        // Resolved once, so a later change of the current directory doesn't move the log, and an invalid path throws
        // here instead of on the writer thread.
        path = System.IO.Path.GetFullPath(path);

        ArgumentOutOfRangeException.ThrowIfLessThan(maxLines, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(linesToErase, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(linesToErase, maxLines);

        options ??= new();

        // The constructor checks the options, so a wrong value throws an exception that has the name of the option.
        if (options.QueueCapacity is int queueCapacity)
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(queueCapacity, 1, $"{nameof(options)}.{nameof(FileSinkOptions.QueueCapacity)}");
        }

        if (options.DisposeTimeout < TimeSpan.Zero && options.DisposeTimeout != Timeout.InfiniteTimeSpan)
        {
            ThrowHelper.ThrowTimeoutNegative(options.DisposeTimeout, $"{nameof(options)}.{nameof(FileSinkOptions.DisposeTimeout)}");
        }

        // Creates the directory and opens the file here, so a path that can't be written throws at construction instead
        // of dropping every line on the writer thread. On .NET, the characters of a name are only checked when the file
        // is opened. The writer keeps that stream for the life of the sink.
        if (System.IO.Path.GetDirectoryName(path) is { Length: > 0 } directory)
        {
            _ = Directory.CreateDirectory(directory);
        }

        var stream = openStream(path);

        // A pipe that takes reads and writes opens without an exception on .NET.
        if (!stream.CanSeek)
        {
            stream.Dispose();
            ThrowHelper.ThrowPathNotSeekable(path);
        }

        Path = path;
        MinimumLevel = minimumLevel;

        var defaultFormatter = LogFormatter.Create(minimumLevel);

        _writer = new(path, stream, maxLines, linesToErase, options, options.Formatter ?? defaultFormatter, defaultFormatter);

        _ = Task.Factory.StartNew(
            _writer.Run,
            CancellationToken.None,
            TaskCreationOptions.LongRunning,
            TaskScheduler.Default);
    }

    /// <inheritdoc/>
    public LogLevel MinimumLevel { get; }

    /// <summary>
    ///     Gets the full path of the file the sink writes to.
    /// </summary>
    public string Path { get; }

    /// <inheritdoc/>
    /// <remarks>
    ///     An event written after <see cref="Dispose"/> is dropped. While the queue is full, the event is dropped and
    ///     counted.
    /// </remarks>
    public void Write(in LogEvent logEvent)
    {
        _writer.Enqueue(logEvent);
    }

    /// <summary>
    ///     Stops the writer and closes the file.
    /// </summary>
    /// <remarks>
    ///     Every call waits up to <see cref="FileSinkOptions.DisposeTimeout"/> for the queued lines to reach the file,
    ///     a second call too. A stuck disk doesn't block disposal unless the timeout is infinite. When the timeout
    ///     passes, the writer drops the lines that are still queued and writes nothing more. A call from the formatter
    ///     always waits for the whole timeout, because the formatter runs on the writer thread.
    /// </remarks>
    public void Dispose()
    {
        _writer.Stop();
    }

    // The stream shares reading and writing, so a reader tailing the file can't break the write. A buffer size of 1 turns
    // the buffer of the stream off, because the writer collects a burst of lines before it writes them.
    private static FileStream OpenFile(string path)
    {
        return new(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.ReadWrite, bufferSize: 1);
    }
}
