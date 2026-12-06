using System;

namespace AslHelp.Logging;

public partial class FileSink
{
    private sealed partial class Writer
    {
        // Reads the start of the content and counts the lines of the file. Leaves the count stale and returns the old
        // count when the file can't be read.
        private int Count()
        {
            try
            {
                _contentStart = FindContentStart();
                _ = FindLineStart(FindScanStart(), int.MaxValue, out int lines);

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

        // Returns the length of the preamble for an empty file, because the first write starts it with the preamble.
        // For a file with content, it returns the length of the preamble or the byte order mark the file starts with.
        // A file that has content without either doesn't get one.
        private long FindContentStart()
        {
            if (_stream.Length == 0)
            {
                return _preamble.Length;
            }

            byte[] buffer = CopyBuffer;
            int wanted = Math.Max(4, _preamble.Length);
            int filled = 0;
            int read;

            _stream.Position = 0;

            while (filled < wanted && (read = _stream.Read(buffer, filled, wanted - filled)) > 0)
            {
                filled += read;
            }

            var head = new ReadOnlySpan<byte>(buffer, 0, filled);

            if (_preamble.Length > 0 && head.StartsWith(_preamble))
            {
                return _preamble.Length;
            }

            byte[][] byteOrderMarks = _lineBreak.Length switch
            {
                1 => _utf8ByteOrderMarks,
                2 => _utf16ByteOrderMarks,
                4 => _utf32ByteOrderMarks,
                _ => [],
            };

            foreach (byte[] byteOrderMark in byteOrderMarks)
            {
                if (head.StartsWith(byteOrderMark))
                {
                    return byteOrderMark.Length;
                }
            }

            return 0;
        }

        // Returns where a scan for line breaks starts, so it compares at the code units the sink appends. Bytes that
        // aren't a whole code unit, such as the end of a file in another encoding, sit before it, and the first trim
        // erases them with the oldest lines.
        private long FindScanStart()
        {
            if (_lineBreak.Length <= 1)
            {
                return _contentStart;
            }

            long length = _stream.Length;

            return length <= _contentStart ? _contentStart : _contentStart + ((length - _contentStart) % _lineBreak.Length);
        }

        // Finds where the line after the first `count` lines from `start` starts, or the end of the file when it has
        // fewer lines. An encoding that writes no bytes for a line break leaves no lines to find.
        private long FindLineStart(long start, int count, out int found)
        {
            found = 0;

            if (_lineBreak.Length == 0)
            {
                return _stream.Length;
            }

            byte[] buffer = CopyBuffer;
            LineBreakScanner scanner = new(_lineBreak);
            long position = start;
            int read;

            _stream.Position = start;

            while ((read = _stream.Read(buffer, 0, buffer.Length)) > 0)
            {
                found += scanner.Scan(new ReadOnlySpan<byte>(buffer, 0, read), count - found, out int end);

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

        // Erases as many multiples of `linesToErase` from the start of the lines as it takes to get to `maxLines` or
        // below, in 1 pass. It moves the lines that stay to the start of the lines and cuts the rest, through the
        // stream the lines are written to, so the file is never opened again. It works in place, so a reader that has
        // the file open without delete sharing can't stop the trim. A failed trim makes the count stale, so the next
        // write counts the lines again.
        private void TrimHead()
        {
            try
            {
                long scanStart = FindScanStart();
                int wanted = LinesToErase(_lines);
                long start = FindLineStart(scanStart, wanted, out int found);

                // The file has fewer lines than counted.
                if (found < wanted)
                {
                    _lines = found;

                    if (found <= maxLines)
                    {
                        return;
                    }

                    wanted = LinesToErase(found);
                    start = FindLineStart(scanStart, wanted, out _);
                }

                _lines = MoveToStart(start, _contentStart);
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

        // Moves the bytes from `from` to the end of the file to `to` and cuts the file after them. Returns the number
        // of line breaks in the bytes it moved, which is the number of lines the file has after the trim.
        private int MoveToStart(long from, long to)
        {
            byte[] buffer = CopyBuffer;
            LineBreakScanner scanner = new(_lineBreak);
            long readPosition = from;
            long writePosition = to;
            int lines = 0;

            while (true)
            {
                _stream.Position = readPosition;
                int read = _stream.Read(buffer, 0, buffer.Length);

                if (read == 0)
                {
                    break;
                }

                if (_lineBreak.Length > 0)
                {
                    lines += scanner.Scan(new ReadOnlySpan<byte>(buffer, 0, read), int.MaxValue, out _);
                }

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
