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

    // Doesn't resolve links, `subst` drives or UNC paths, so 2 such paths to the same file get 2 locks.
    internal static string GetLockName(string path)
    {
        // Ignores letter case on Windows and macOS, because their file systems do by default.
        if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows) || RuntimeInformation.IsOSPlatform(OSPlatform.OSX))
        {
            path = path.ToUpperInvariant();
        }

        // Hashes the path, because a lock name can't be as long as a path or contain all of its characters.
        using var sha256 = SHA256.Create();
        byte[] hash = sha256.ComputeHash(Encoding.UTF8.GetBytes(path));

        StringBuilder name = new(LockNamePrefix, LockNamePrefix.Length + (hash.Length * 2));

        foreach (byte b in hash)
        {
            _ = name.Append(b.ToString("x2", System.Globalization.CultureInfo.InvariantCulture));
        }

        return name.ToString();
    }

    private sealed partial class FileWriter
    {
        // Returns `null` when the lock can't be opened, such as when another user created it.
        private static Mutex? OpenLock(string path)
        {
            try
            {
                // Uses the `Global\` scope, so the sinks of every session share the lock.
                return new Mutex(initiallyOwned: false, "Global\\" + GetLockName(path));
            }
            catch (Exception e) when (e is UnauthorizedAccessException or IOException or WaitHandleCannotBeOpenedException or ArgumentException or PlatformNotSupportedException)
            {
                return null;
            }
        }

        private bool TryEnterLock()
        {
            if (_lock is null)
            {
                return false;
            }

            bool hasLock;

            try
            {
                // Doesn't wait again after a timeout, because every line would wait 5 seconds while the file is past `maxLines`.
                hasLock = _lock.WaitOne(_lockTimedOut ? 0 : LockTimeoutMilliseconds);
            }
            catch (AbandonedMutexException)
            {
                // Marks the count as stale, because the owner that ended with the lock can have left a trim half done.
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
