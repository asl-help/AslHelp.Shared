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

        // Counts the lines of the file. Leaves the count stale and returns the old count when the file can't be read.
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

        // Counts the lines of the file again when the count is stale, then trims the file when it has too many lines.
        private void TrimIfDue()
        {
            if (_isStale)
            {
                _lines = Count();
            }

            if (!_isStale && _lines > maxLines)
            {
                TrimHead();
            }
        }

        // Erases as many multiples of `linesToErase` from the start of the file as it takes to get to `maxLines` or
        // below, in 1 pass. It moves the lines that stay to the start of the file and cuts the rest, through the
        // stream the lines are written to, so the file is never opened again. It works in place, so a reader that has
        // the file open without delete sharing can't stop the trim. A failed trim makes the count stale, so the next
        // write counts the lines again.
        private void TrimHead()
        {
            try
            {
                int wanted = LinesToErase(_lines);
                long start = FindLineStart(wanted, out int found);

                // The file has fewer lines than counted.
                if (found < wanted)
                {
                    _lines = found;

                    if (found <= maxLines)
                    {
                        return;
                    }

                    wanted = LinesToErase(found);
                    start = FindLineStart(wanted, out _);
                }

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

        // Moves the bytes from `from` to the end of the file to its start and cuts the file after them. Returns the
        // number of line breaks in the bytes it moved, which is the number of lines the file has after the trim.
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
