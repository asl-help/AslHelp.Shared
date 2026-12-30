using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace AslHelp.Logging;

/// <summary>
///     Represents a sink that appends log lines to a UTF-8 file on its own thread.
/// </summary>
/// <remarks>
///     Several sinks and processes can write to the same file, because they share a lock for it.
///     A sink that doesn't get the lock within 5 seconds writes without it and doesn't trim the file.
///     A sink that can't open the lock also writes without it. A line can be torn in both cases.
/// </remarks>
public sealed partial class FileSink
    : ILogSink
{
    private readonly Writer _writer;

    /// <summary>
    ///     Initializes a new instance of the <see cref="FileSink"/> class.
    /// </summary>
    /// <param name="path">The file to write to. A missing directory is created.</param>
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
    /// <remarks>
    ///     A trim erases multiples of <paramref name="linesToErase"/> until the file has <paramref name="maxLines"/> lines
    ///     or fewer.
    ///     Each trim rewrites the file, so a small <paramref name="linesToErase"/> causes a rewrite for almost every line.
    /// </remarks>
    public FileSink(string path, LogLevel minimumLevel, int maxLines, int linesToErase, FileSinkOptions? options = null)
        : this(path, minimumLevel, maxLines, linesToErase, options, OpenFile) { }

    // Takes the function that opens the file, so a test can pass a stream that can't seek, reads in small pieces or fails a write.
    internal FileSink(string path, LogLevel minimumLevel, int maxLines, int linesToErase, FileSinkOptions? options, Func<string, Stream> openStream)
    {
        ArgumentNullException.ThrowIfNull(path);

        // Uses the full path, because every sink for the file has to get the same lock name.
        path = System.IO.Path.GetFullPath(path);

        ArgumentOutOfRangeException.ThrowIfLessThan(maxLines, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(linesToErase, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(linesToErase, maxLines);

        options ??= new();

        if (options.QueueCapacity is int queueCapacity)
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(queueCapacity, 1, $"{nameof(options)}.{nameof(FileSinkOptions.QueueCapacity)}");
        }

        if (options.DisposeTimeout < TimeSpan.Zero && options.DisposeTimeout != Timeout.InfiniteTimeSpan)
        {
            ThrowHelper.ThrowTimeoutNegative(options.DisposeTimeout, $"{nameof(options)}.{nameof(FileSinkOptions.DisposeTimeout)}");
        }

        if (System.IO.Path.GetDirectoryName(path) is { Length: > 0 } directory)
        {
            _ = Directory.CreateDirectory(directory);
        }

        // Opens the file before the writer starts, because an exception on the writer thread wouldn't reach the caller.
        var stream = openStream(path);

        // Checks the stream, because .NET opens a pipe for reads and writes without an exception.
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
    ///     An event is dropped while the queue is full, when <see cref="FileSinkOptions.Formatter"/> throws or returns
    ///     <see langword="null"/>, or when the write to the file fails. The sink counts these events and writes 1 line
    ///     with the counts in the default format once it can write again.
    ///     An event written after <see cref="Dispose"/> is dropped without being counted.
    /// </remarks>
    public void Write(in LogEvent logEvent)
    {
        _writer.Enqueue(logEvent);
    }

    /// <summary>
    ///     Stops the writer and closes the file.
    /// </summary>
    /// <remarks>
    ///     Every call waits up to <see cref="FileSinkOptions.DisposeTimeout"/> for the queued lines to be written, even a
    ///     second call.
    ///     A call from the formatter always waits for the whole timeout, because it blocks the writer thread.
    /// </remarks>
    public void Dispose()
    {
        _writer.Stop();
    }

    // Shares reading and writing, because readers and other sinks can have the file open.
    // Turns the buffer of the stream off with a size of 1, because the writer has its own buffer.
    private static FileStream OpenFile(string path)
    {
        return new(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.ReadWrite, bufferSize: 1);
    }
}
