using System;
using System.IO;
using System.Text;

namespace AslHelp.Logging.Tests;

// Writes the first `bytesBeforeFailure` bytes of each of the first `failingWrites` writes and then throws `Failure`.
internal sealed class FaultyStream : MemoryStream
{
    private readonly int _bytesBeforeFailure;
    private readonly int _failingWrites;

    private volatile bool _failsReads;
    private int _flushes;
    private volatile int _writes;

    public FaultyStream(string content = "", int failingWrites = 0, int bytesBeforeFailure = 0)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(content);

        base.Write(bytes, 0, bytes.Length);

        _bytesBeforeFailure = bytesBeforeFailure;
        _failingWrites = failingWrites;
    }

    public int FailingFlushes { get; set; }

    public bool FailsReads
    {
        get => _failsReads;
        set => _failsReads = value;
    }

    public Exception Failure { get; set; } = new IOException();

    // Counts every write, also a failed write.
    public int Writes => _writes;

    public override void Flush()
    {
        if (_flushes++ < FailingFlushes)
        {
            throw Failure;
        }
    }

    public override int Read(byte[] buffer, int offset, int count)
    {
        return FailsReads ? throw new IOException() : base.Read(buffer, offset, count);
    }

    public override void Write(byte[] buffer, int offset, int count)
    {
        bool fails = _writes < _failingWrites;

        base.Write(buffer, offset, fails ? _bytesBeforeFailure : count);
        _writes++;

        if (fails)
        {
            throw Failure;
        }
    }
}
