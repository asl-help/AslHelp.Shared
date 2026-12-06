using System;

namespace AslHelp.Logging;

public partial class FileSink
{
    /// <summary>
    ///     Provides a count of the line breaks in bytes that are read in pieces of any size.
    /// </summary>
    /// <remarks>
    ///     The scanner compares at every multiple of the length of a line break from where the scan started, because in
    ///     UTF-16 and UTF-32 the bytes of a line break also occur across 2 other code units. It keeps a partial match
    ///     from the end of one piece for the next one.
    /// </remarks>
    private struct LineBreakScanner(byte[] lineBreak)
    {
        private bool _isMatch;
        private int _unitOffset;

        // Counts the line breaks in `bytes` until it found `limit` of them. Sets `end` to the index after the last one
        // it counted when it reached `limit`, or to the length of `bytes` when it didn't.
        public int Scan(ReadOnlySpan<byte> bytes, int limit, out int end)
        {
            int found = 0;

            if (lineBreak.Length == 1)
            {
                int next = 0;
                int index;

                while (found < limit && (index = bytes.Slice(next).IndexOf(lineBreak[0])) >= 0)
                {
                    next += index + 1;
                    found++;
                }

                end = found == limit ? next : bytes.Length;
                return found;
            }

            for (int i = 0; i < bytes.Length; i++)
            {
                _isMatch = (_unitOffset == 0 || _isMatch) && bytes[i] == lineBreak[_unitOffset];

                if (++_unitOffset < lineBreak.Length)
                {
                    continue;
                }

                _unitOffset = 0;

                if (_isMatch && ++found == limit)
                {
                    end = i + 1;
                    return found;
                }
            }

            end = bytes.Length;
            return found;
        }
    }
}
