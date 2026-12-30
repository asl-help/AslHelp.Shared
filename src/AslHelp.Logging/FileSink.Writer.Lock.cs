using System;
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

        // Waits up to 5 seconds for the lock of the file. Returns false when the writer goes on without the lock. After a
        // timeout, it only checks the lock without waiting until it gets the lock again, because a file at its maximum
        // takes the lock for every line. A lock that a process that ended still had counts as taken. It makes the count
        // stale, because that process can have left the file half written.
        private bool TryEnterLock()
        {
            if (_lock is null)
            {
                return false;
            }

            bool hasLock;

            try
            {
                hasLock = _lock.WaitOne(_lockTimedOut ? 0 : LockTimeoutMilliseconds);
            }
            catch (AbandonedMutexException)
            {
                _isStale = true;
                hasLock = true;
            }

            _lockTimedOut = !hasLock;
            return hasLock;
        }

        private void ExitLock()
        {
            _lock?.ReleaseMutex();
        }
    }
}
