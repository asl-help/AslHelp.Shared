using System;
using System.Text;

namespace AslHelp.Logging;

public partial class FileSink
{
    /// <summary>
    ///     Provides the encoding of a sink and the bytes it writes for a line break and a preamble.
    /// </summary>
    /// <remarks>
    ///     The sink computes them before it opens the file, so an encoding of the caller's that throws doesn't leave the
    ///     file or the lock open.
    /// </remarks>
    /// <param name="Encoding">The encoding of the file.</param>
    /// <param name="LineBreak">The bytes of <c>"\n"</c>, or no bytes when the encoding throws for it.</param>
    /// <param name="NewLine">The bytes of <see cref="Environment.NewLine"/>, or no bytes when the encoding throws for it.</param>
    /// <param name="Preamble">The preamble of the encoding.</param>
    private readonly record struct EncodedText(
        Encoding Encoding,
        byte[] LineBreak,
        byte[] NewLine,
        byte[] Preamble)
    {
        private static readonly UTF8Encoding _defaultEncoding = new(encoderShouldEmitUTF8Identifier: false);

        public static EncodedText Create(Encoding? encoding)
        {
            encoding ??= _defaultEncoding;

            return new(encoding, GetBytesOrNone(encoding, "\n"), GetBytesOrNone(encoding, Environment.NewLine), encoding.GetPreamble());
        }

        // Returns no bytes when the encoding throws for the text, so the writer treats it like an encoding that writes
        // no bytes for a line break.
        private static byte[] GetBytesOrNone(Encoding encoding, string text)
        {
            try
            {
                return encoding.GetBytes(text);
            }
            catch (EncoderFallbackException)
            {
                return [];
            }
        }
    }
}
