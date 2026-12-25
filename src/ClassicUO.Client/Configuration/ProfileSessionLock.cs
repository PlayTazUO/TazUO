#nullable enable

using System;
using System.IO;
using ClassicUO.Utility.Logging;

namespace ClassicUO.Configuration;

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

    private FileStream? _handle;

    /// <summary>Returns the path of the lock file guarding <paramref name="profileFilePath"/>.</summary>
    /// <param name="profileFilePath">The path of the profile JSON file.</param>
    public static string GetLockPath(string profileFilePath) =>
        Path.Combine(Path.GetDirectoryName(profileFilePath) ?? string.Empty, LockFileName);

    /// <summary>
    /// Attempts to take ownership of the profile at <paramref name="profileFilePath"/> without waiting.
    /// Returns <see langword="null"/> when another client already owns it or the lock cannot be opened.
    /// </summary>
    /// <param name="profileFilePath">The path of the profile JSON file.</param>
    /// <returns>The ownership handle, or <see langword="null"/> when the profile is unavailable.</returns>
    public static ProfileSessionLock? TryAcquire(string profileFilePath)
    {
        string lockPath = GetLockPath(profileFilePath);

        try
        {
            string? directory = Path.GetDirectoryName(lockPath);

            if (!string.IsNullOrEmpty(directory))
                Directory.CreateDirectory(directory);

            var handle = new FileStream(lockPath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            return new ProfileSessionLock(handle);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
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

        try
        {
            using var handle = new FileStream(lockPath, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
            return false;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return true;
        }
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
}
