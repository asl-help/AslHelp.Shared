using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

namespace AslHelp.Logging;

public partial class FileSink
{
    private const string LockNamePrefix = "AslHelp.Logging.FileSink.";

    // Returns the name of the lock that every sink for the file shares, without the `Global\` scope. It hashes the
    // path, because a lock name is shorter than a path and can't have every character of one. The path is folded to
    // upper case on Windows and macOS, because their file systems compare names without case by default. Linux
    // compares names with case, so the path stays as it is there. Only letter case is folded, so 2 spellings of 1 file
    // through a link, a `subst` drive or a UNC path against a drive letter get 2 locks.
    internal static string GetLockName(string path)
    {
        if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows) || RuntimeInformation.IsOSPlatform(OSPlatform.OSX))
        {
            path = path.ToUpperInvariant();
        }

        using var sha256 = SHA256.Create();
        byte[] hash = sha256.ComputeHash(Encoding.UTF8.GetBytes(path));

        StringBuilder name = new(LockNamePrefix, LockNamePrefix.Length + (hash.Length * 2));

        foreach (byte b in hash)
        {
            _ = name.Append(b.ToString("x2", System.Globalization.CultureInfo.InvariantCulture));
        }

        return name.ToString();
    }

    private sealed partial class Writer
    {
        // Opens the lock that every sink for the file shares. It tries the global name first, so the processes of every
        // session share the lock. When that is refused, it opens the plain name, a lock that only the processes of this
        // session share. Only when both fail, such as when another user created both, does the writer work without a
        // lock.
        private static Mutex? OpenLock(string path)
        {
            string name = GetLockName(path);

            foreach (string scopedName in (ReadOnlySpan<string>)["Global\\" + name, name])
            {
                try
                {
                    return new Mutex(initiallyOwned: false, scopedName);
                }
                catch (Exception e) when (e is UnauthorizedAccessException or IOException or WaitHandleCannotBeOpenedException or ArgumentException or PlatformNotSupportedException)
                {
                }
            }

            return null;
        }

        private static long ToTimestampTicks(int milliseconds)
        {
            return milliseconds * Stopwatch.Frequency / 1000;
        }

        // Waits for the lock of the file until the lock deadline. Returns false when the sink stopped waiting for the
        // writer, which then writes nothing. Otherwise returns true and sets `hasLock` to whether the writer has the
        // lock. Without a lock object or after the deadline, the writer goes on without the lock. After a timeout, it
        // only checks the lock without waiting until it gets the lock again. A lock that a process that ended still
        // had counts as taken, and it makes the count stale, because that process can have left the file half written.
        private bool TryEnterLock(out bool hasLock)
        {
            hasLock = false;

            if (_lock is null)
            {
                return !_isAbandoned;
            }

            // Checks the lock without waiting first, so a free lock costs no timing.
            if (!TryWaitForLock(0))
            {
                if (_lockTimedOut)
                {
                    return !_isAbandoned;
                }

                long start = Stopwatch.GetTimestamp();

                while (true)
                {
                    long remaining = FindLockDeadline(start) - Stopwatch.GetTimestamp();

                    if (remaining <= 0)
                    {
                        _lockTimedOut = true;
                        return !_isAbandoned;
                    }

                    long poll = ToTimestampTicks(LockPollMilliseconds);
                    int wait = remaining >= poll ? LockPollMilliseconds : (int)(remaining * 1000 / Stopwatch.Frequency) + 1;

                    if (TryWaitForLock(wait))
                    {
                        break;
                    }

                    if (_isAbandoned)
                    {
                        return false;
                    }
                }
            }

            if (_isAbandoned)
            {
                _lock.ReleaseMutex();
                return false;
            }

            _lockTimedOut = false;
            hasLock = true;
            return true;
        }

        private bool TryWaitForLock(int milliseconds)
        {
            try
            {
                return _lock!.WaitOne(milliseconds);
            }
            catch (AbandonedMutexException)
            {
                _isStale = true;
                return true;
            }
        }

        // Returns when a wait for the lock that started at `start` ends: after the lock timeout, and once the sink is
        // stopping, after half the dispose timeout from the first call to Stop, so the writer still has time to write
        // its lines without the lock before the sink stops waiting for it.
        private long FindLockDeadline(long start)
        {
            long deadline = _lockTimeout == Timeout.Infinite ? long.MaxValue : start + ToTimestampTicks(_lockTimeout);
            long stopStarted = Volatile.Read(ref _stopStarted);

            if (stopStarted != 0 && _stopTimeout != Timeout.Infinite)
            {
                deadline = Math.Min(deadline, stopStarted + ToTimestampTicks(_stopTimeout / 2));
            }

            return deadline;
        }

        private void ExitLock()
        {
            _lock?.ReleaseMutex();
        }
    }
}
