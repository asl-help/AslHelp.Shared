using System;

namespace AslHelp.Logging;

public partial class FileSink
{
    private sealed partial class Writer
    {
        // Counts up to `limit` line breaks and sets `end` to the index after the last one it counted.
        private static int CountLineBreaks(ReadOnlySpan<byte> bytes, int limit, out int end)
        {
            int found = 0;
            int index;

            end = 0;

            while (found < limit && (index = bytes.Slice(end).IndexOf((byte)'\n')) >= 0)
            {
                end += index + 1;
                found++;
            }

            return found;
        }

        // Returns the old count when the file can't be read, because the next write counts the lines again.
        private int Count()
        {
            try
            {
                _ = FindLineStart(int.MaxValue, out int lines);

                _end = _stream.Length;
                _isStale = false;

                return lines;
            }
            catch (Exception e) when (IsWriteFailure(e))
            {
                _isStale = true;
                return _lines;
            }
        }

        // Finds where the line after the first `count` lines starts, or the end of the file when it has fewer lines.
        private long FindLineStart(int count, out int found)
        {
            byte[] buffer = CopyBuffer;
            long position = 0;
            int read;

            found = 0;
            _stream.Position = 0;

            while ((read = _stream.Read(buffer, 0, buffer.Length)) > 0)
            {
                found += CountLineBreaks(new ReadOnlySpan<byte>(buffer, 0, read), count - found, out int end);

                if (found == count)
                {
                    return position + end;
                }

                position += read;
            }

            return position;
        }

        private void TrimIfDue()
        {
            // Counts again before each trim, because another sink can have trimmed the file and left it at the same length.
            if (_isStale || _lines > maxLines)
            {
                _lines = Count();
            }

            if (!_isStale && _lines > maxLines)
            {
                TrimHead();
            }
        }

        // Trims the file in place, because the file can't be replaced while a reader has it open without delete sharing.
        private void TrimHead()
        {
            try
            {
                long start = FindLineStart(LinesToErase(_lines), out _);

                _lines = MoveToStart(start);
                _end = _stream.Length;
            }
            catch (Exception e) when (IsWriteFailure(e))
            {
                _isStale = true;
            }
        }

        private int LinesToErase(int lines)
        {
            long excess = (long)lines - maxLines;
            long multiples = (excess + linesToErase - 1) / linesToErase;

            return (int)Math.Min(multiples * linesToErase, lines);
        }

        // Moves the bytes from `from` on to the start of the file, cuts the rest and returns the number of lines that are left.
        private int MoveToStart(long from)
        {
            byte[] buffer = CopyBuffer;
            long readPosition = from;
            long writePosition = 0;
            int lines = 0;

            while (true)
            {
                _stream.Position = readPosition;
                int read = _stream.Read(buffer, 0, buffer.Length);

                if (read == 0)
                {
                    break;
                }

                lines += CountLineBreaks(new ReadOnlySpan<byte>(buffer, 0, read), int.MaxValue, out _);

                _stream.Position = writePosition;
                _stream.Write(buffer, 0, read);

                readPosition += read;
                writePosition += read;
            }

            _stream.SetLength(writePosition);
            return lines;
        }
    }
}
