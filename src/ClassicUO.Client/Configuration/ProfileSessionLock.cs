#nullable enable

using System;
using System.IO;
using System.Threading;
using ClassicUO.Utility.Logging;

namespace ClassicUO.Configuration;

/// <summary>Thrown when a character profile cannot be owned for this client session.</summary>
internal sealed class ProfileOwnershipException : IOException
{
    /// <param name="message">The user-facing reason ownership was refused.</param>
    public ProfileOwnershipException(string message) : base(message) { }
}

/// <summary>Outcome of trying to take ownership of a character profile.</summary>
internal enum ProfileSessionLockOutcome
{
    /// <summary>The caller now owns the profile.</summary>
    Acquired,

    /// <summary>Another client owns the profile.</summary>
    InUse,

    /// <summary>The lock file could not be opened for reasons other than contention.</summary>
    Failed
}

/// <summary>
/// Exclusive ownership hold for a character's <c>profile.json</c> while a client has it loaded.
/// <para>
/// Backed by an exclusively opened <c>profile.lock</c> file beside the profile. The operating system
/// closes the handle when the owner exits or crashes, so a leftover lock file never blocks a later client.
/// </para>
/// </summary>
internal sealed class ProfileSessionLock : IDisposable
{
    private const string LockFileName = "profile.lock";

    /// <summary>Win32 sharing/lock violation HRESULTs that mean another owner holds the file.</summary>
    private const int ERROR_SHARING_VIOLATION = unchecked((int)0x80070020);
    private const int ERROR_LOCK_VIOLATION = unchecked((int)0x80070021);

    /// <summary>Linux/BSD EAGAIN/EWOULDBLOCK returned by <see cref="FileStream"/> on a held share lock.</summary>
    private const int EAGAIN_LINUX = 11;
    private const int EWOULDBLOCK_BSD = 35;

    private FileStream? _handle;

    /// <summary>Returns the path of the lock file guarding <paramref name="profileFilePath"/>.</summary>
    /// <param name="profileFilePath">The path of the profile JSON file.</param>
    public static string GetLockPath(string profileFilePath) =>
        Path.Combine(Path.GetDirectoryName(profileFilePath) ?? string.Empty, LockFileName);

    /// <summary>
    /// Attempts to take ownership of the profile at <paramref name="profileFilePath"/> without waiting.
    /// </summary>
    /// <param name="profileFilePath">The path of the profile JSON file.</param>
    /// <param name="ownership">The ownership handle when the outcome is <see cref="ProfileSessionLockOutcome.Acquired"/>.</param>
    /// <returns>Whether the profile was acquired, is owned by another client, or could not be opened.</returns>
    public static ProfileSessionLockOutcome TryAcquire(
        string profileFilePath,
        out ProfileSessionLock? ownership
    )
    {
        ownership = null;
        string lockPath = GetLockPath(profileFilePath);

        try
        {
            string? directory = Path.GetDirectoryName(lockPath);

            if (!string.IsNullOrEmpty(directory))
                Directory.CreateDirectory(directory);

            var handle = new FileStream(lockPath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            ownership = new ProfileSessionLock(handle);
            return ProfileSessionLockOutcome.Acquired;
        }
        catch (IOException e) when (IsContention(e))
        {
            return ProfileSessionLockOutcome.InUse;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Log.Warn($"Could not open profile session lock '{lockPath}': {e.Message}");
            return ProfileSessionLockOutcome.Failed;
        }
    }

    /// <summary>
    /// Tries to take ownership, retrying briefly while another operation (such as a targeted patch) holds
    /// the profile. A real second client still leaves the profile in use at the deadline.
    /// </summary>
    /// <param name="profileFilePath">The path of the profile JSON file.</param>
    /// <param name="timeout">How long to wait for a transient holder to release the lock.</param>
    /// <param name="ownership">The ownership handle when the outcome is <see cref="ProfileSessionLockOutcome.Acquired"/>.</param>
    /// <returns>The final acquisition outcome.</returns>
    public static ProfileSessionLockOutcome Acquire(
        string profileFilePath,
        TimeSpan timeout,
        out ProfileSessionLock? ownership
    )
    {
        long deadline = Environment.TickCount64 + (long)Math.Max(0, timeout.TotalMilliseconds);

        while (true)
        {
            ProfileSessionLockOutcome outcome = TryAcquire(profileFilePath, out ownership);

            if (outcome != ProfileSessionLockOutcome.InUse || Environment.TickCount64 >= deadline)
                return outcome;

            Thread.Sleep(25);
        }
    }

    /// <summary>
    /// Whether a profile is currently owned by another client. A missing lock file is never locked.
    /// </summary>
    /// <param name="profileFilePath">The path of the profile JSON file.</param>
    public static bool IsLocked(string profileFilePath)
    {
        string lockPath = GetLockPath(profileFilePath);

        if (!File.Exists(lockPath))
            return false;

        ProfileSessionLockOutcome outcome = TryAcquire(profileFilePath, out ProfileSessionLock? ownership);

        if (outcome == ProfileSessionLockOutcome.Acquired)
        {
            ownership?.Dispose();
            return false;
        }

        return outcome == ProfileSessionLockOutcome.InUse;
    }

    /// <summary>Releases ownership of the profile.</summary>
    public void Dispose()
    {
        FileStream? handle = _handle;
        _handle = null;

        try
        {
            handle?.Dispose();
        }
        catch (Exception e)
        {
            Log.Warn($"Failed to release profile session lock: {e.Message}");
        }
    }

    private ProfileSessionLock(FileStream handle)
    {
        _handle = handle;
    }

    private static bool IsContention(IOException e) =>
        e.HResult switch
        {
            ERROR_SHARING_VIOLATION or ERROR_LOCK_VIOLATION => true,
            EAGAIN_LINUX or EWOULDBLOCK_BSD => true,
            _ => false
        };
}
