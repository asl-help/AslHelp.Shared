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
///         the code that writes a line. <see cref="FileSinkOptions.QueueCapacity"/> bounds the queue.
///         <see cref="FileSinkOptions.FullMode"/> sets whether a write waits while the queue is full or drops the new
///         event and counts it. A write that fails drops the lines that haven't reached the file yet. A line that can't
///         be formatted or encoded is dropped too. The writer counts each kind and writes one line with the counts once
///         it writes again.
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
///         burst finds the end of the file where it
///         didn't leave it, another sink changed the file, so the sink counts the lines of the file again before it
///         decides whether to trim. The lock is shared by every session. When that is refused, the sink takes a lock
///         that only its own session shares, and only when that fails too does it write without a lock. After
///         <see cref="FileSinkOptions.LockTimeout"/>, the sink writes the burst without the lock and skips the trim,
///         so a line of another sink can then be torn. A file that can seek but not read is written to with the lock,
///         without a count or a trim. A path that can't seek, such as a pipe, is only written to.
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
    ///     <see cref="FileSinkOptions.DisposeTimeout"/> or <see cref="FileSinkOptions.LockTimeout"/> is negative and
    ///     isn't <see cref="Timeout.InfiniteTimeSpan"/>.
    /// </exception>
    /// <exception cref="IOException">
    ///     The file can't be opened for writing, such as for a name with characters the file system doesn't allow, or
    ///     its directory can't be created.
    /// </exception>
    /// <exception cref="NotSupportedException">
    ///     <paramref name="path"/> has a colon that isn't part of a drive.
    /// </exception>
    /// <exception cref="UnauthorizedAccessException">
    ///     The file can't be written, such as when <paramref name="path"/> is a directory.
    /// </exception>
    public FileSink(string path, LogLevel minimumLevel, int maxLines, int linesToErase, FileSinkOptions? options = null)
        : this(path, minimumLevel, maxLines, linesToErase, options, OpenFile) { }

    // Takes the function that opens the file, so a test can give the writer a stream that can't seek or reads in
    // small pieces.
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

        if (options.LockTimeout < TimeSpan.Zero && options.LockTimeout != Timeout.InfiniteTimeSpan)
        {
            ThrowHelper.ThrowTimeoutNegative(options.LockTimeout, $"{nameof(options)}.{nameof(FileSinkOptions.LockTimeout)}");
        }

        // Computed before the file is opened, so an encoding that throws doesn't leave the file open.
        var text = EncodedText.Create(options.Encoding);

        // Creates the directory here, and the constructor opens the file here too, a second time for writing only when
        // reading is refused, so a path that can't be written throws at construction instead of dropping every line
        // on the writer thread. On .NET, the characters of a name are
        // only checked when the file is opened. The writer keeps that stream for the life of the sink. A device path,
        // such as a named pipe, has no directory to create.
        if (!IsDevicePath(path) && System.IO.Path.GetDirectoryName(path) is { Length: > 0 } directory)
        {
            _ = Directory.CreateDirectory(directory);
        }

        Path = path;
        MinimumLevel = minimumLevel;

        var defaultFormatter = LogFormatter.Create(minimumLevel);

        _writer = new(path, openStream(path), text, maxLines, linesToErase, options, options.Formatter ?? defaultFormatter, defaultFormatter);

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
    ///     counted, or the write waits for room when <see cref="FileSinkOptions.FullMode"/> is
    ///     <see cref="FileSinkFullMode.Wait"/>. A waiting write returns when the sink is disposed. Its event is
    ///     dropped.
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
    ///     passes, the writer drops the lines that are still queued and writes nothing more. On the writer thread of a
    ///     file sink, such as in a formatter, the call stops the sink without waiting, because that thread can be the
    ///     one it would wait for.
    /// </remarks>
    public void Dispose()
    {
        _writer.Stop();
    }

    // Returns true for a Windows device path, such as `\\.\pipe\name`.
    private static bool IsDevicePath(string path)
    {
        return path.StartsWith(@"\\.\", StringComparison.Ordinal) || path.StartsWith(@"\\?\", StringComparison.Ordinal);
    }

    // Opens the file on the thread that creates the sink, so a path that can't be written throws there. It opens the
    // file for reading and writing, so the writer can count and trim it. When reading is refused, such as by a pipe
    // that only takes writes, it opens the file again for writing only. A stream that can't seek is used as it is,
    // because the writer only writes to it, and a second open of a pipe with a single instance can fail. The stream
    // shares reading and writing, so a reader tailing the file can't break the write. It has no buffer of its own,
    // because the writer collects a burst of lines before it writes them.
    private static FileStream OpenFile(string path)
    {
        try
        {
            return new(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.ReadWrite, bufferSize: 1);
        }
        catch (UnauthorizedAccessException)
        {
            return new(path, FileMode.OpenOrCreate, FileAccess.Write, FileShare.ReadWrite, bufferSize: 1);
        }
    }
}
