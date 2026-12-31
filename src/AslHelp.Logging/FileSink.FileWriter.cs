using System;
using System.IO;
using System.Security;
using System.Threading;

namespace AslHelp.Logging;

public partial class FileSink
{
    /// <summary>
    ///     Provides the writer that appends to the file inside the lock and trims the file.
    /// </summary>
    private sealed partial class FileWriter(
        string path,
        Stream stream,
        LogLevel minimumLevel,
        int maxLines,
        int linesToErase,
        StreamSinkOptions options)
        : Writer(stream, minimumLevel, options, leaveOpen: false)
    {
        private const int CopyBufferSize = 81920;

        // Bounds the wait for the lock, because a process that is suspended while it has the lock doesn't release it.
        private const int LockTimeoutMilliseconds = 5000;

        private readonly Mutex? _lock = OpenLock(path);

        // The end of the file after the last write or trim of this writer.
        private long _end;

        // Set when `_lines` can be wrong, such as after a failed write or a write of another sink.
        private bool _isStale;

        // Includes the lines that are still in the buffer.
        private int _lines;

        private bool _lockTimedOut;

        // The lines in the buffer.
        private int _unflushedLines;

        // Reused, because a trim can follow every line.
        private byte[] CopyBuffer => field ??= new byte[CopyBufferSize];

        // Counts the lines of the file inside the lock, because another sink can be trimming it.
        protected override void Open()
        {
            bool hasLock = TryEnterLock();

            try
            {
                _lines = Count();
            }
            finally
            {
                if (hasLock)
                {
                    ExitLock();
                }
            }
        }

        protected override void Append(string line)
        {
            // Counts the line breaks in the line, because the formatter of the caller can write some.
            int lines = CountLineBreaks(line) + 1;

            // Counts before the append, because a flush in `base.Append` reads both counts.
            _unflushedLines += lines;
            _lines += lines;

            base.Append(line);

            // Flushes past `maxLines`, because `WritePending` also trims the file.
            if (_lines > maxLines)
            {
                Flush();
            }
        }

        protected override void WritePending(byte[] pending, int length)
        {
            // Takes the lock once for the write and the trim, because another sink could change the file between them.
            bool hasLock = TryEnterLock();

            try
            {
                // Checks again, because `Stop` can time out while the writer waits for the lock.
                if (IsAbandoned)
                {
                    return;
                }

                // Skips the trim while another sink has the lock, because that sink can be writing the file.
                // Trims when there is no lock, because the file would never be trimmed otherwise.
                if (WriteAtEnd(pending, length) && (hasLock || _lock is null))
                {
                    TrimIfDue();
                }
            }
            finally
            {
                if (hasLock)
                {
                    ExitLock();
                }
            }
        }

        protected override void Close()
        {
            base.Close();
            _lock?.Dispose();
        }

        private static int CountLineBreaks(string text)
        {
            int count = 0;
            int index = -1;

            while ((index = text.IndexOf('\n', index + 1)) >= 0)
            {
                count++;
            }

            return count;
        }

        private static bool IsWriteFailure(Exception e)
        {
            return e is IOException or UnauthorizedAccessException or NotSupportedException or SecurityException;
        }

        private bool WriteAtEnd(byte[] pending, int length)
        {
            try
            {
                long end = Stream.Seek(0, SeekOrigin.End);

                // Marks the count as stale, because another sink wrote or trimmed the file.
                if (end != _end)
                {
                    _isStale = true;
                }

                // Clears the stale mark, because an empty file only gets the lines of the buffer.
                if (end == 0)
                {
                    _lines = _unflushedLines;
                    _isStale = false;
                }

                Stream.Write(pending, 0, length);
                _end = end + length;
            }
            catch (Exception e) when (IsWriteFailure(e))
            {
                DropPending();
                _unflushedLines = 0;

                // Marks the count as stale, because a part of the buffer can have reached the file.
                _isStale = true;

                return false;
            }

            ClearPending();
            _unflushedLines = 0;

            return true;
        }
    }
}
