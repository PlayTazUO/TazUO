#nullable enable

using System;
using System.IO;
using ClassicUO.IO;
using ClassicUO.Utility.Logging;

namespace ClassicUO.Configuration;

/// <summary>
///     Marks a <see cref="JsonSave{T}" /> whose changes are auto-saved after a short debounce and
///     announced to other running clients through a shared lock file, so they reload the updated
///     settings.
/// </summary>
public interface ISharedSettingsSave { }

/// <summary>
///     The shared lock file that announces saves of the scoped settings files. Lives beside the settings
///     file it belongs to and holds a token unique to each save; clients watch the token instead of the
///     settings file itself so they can distinguish another client's update from their own save.
/// </summary>
internal static class SharedSettingsLock
{
    /// <summary>Name of the lock file inside each scope directory.</summary>
    public const string LockFileName = "settings.lock";

    /// <summary>Identifies tokens published by this client process, so it skips reloading its own saves.</summary>
    private static readonly string _processToken = Guid.NewGuid().ToString("N");

    /// <summary>Returns the lock file path for <paramref name="settingsFilePath" />.</summary>
    /// <param name="settingsFilePath">The scoped settings file whose saves the lock file announces.</param>
    public static string GetLockPath(string settingsFilePath) =>
        Path.Combine(Path.GetDirectoryName(settingsFilePath) ?? string.Empty, LockFileName);

    /// <summary>
    ///     Publishes a fresh token for <paramref name="settingsFilePath" />. Best effort: a failed write
    ///     is logged and never fails the save that triggered it.
    /// </summary>
    /// <param name="settingsFilePath">The scoped settings file that was just saved.</param>
    public static void Notify(string settingsFilePath)
    {
        string lockPath = GetLockPath(settingsFilePath);
        string token = $"{_processToken}:{Guid.NewGuid():N}";

        try
        {
            AtomicFile.Write(lockPath, token, flushToDisk: false);
        }
        catch (Exception e)
        {
            Log.Warn($"Failed to publish shared settings lock '{lockPath}': {e.Message}");
        }
    }

    /// <summary>Reads the current lock token, or null when the file is missing or unreadable.</summary>
    /// <param name="settingsFilePath">The scoped settings file whose lock file to read.</param>
    public static string? Read(string settingsFilePath)
    {
        string lockPath = GetLockPath(settingsFilePath);

        try
        {
            if (!File.Exists(lockPath))
                return null;

            // Shared delete so a concurrent atomic publish can replace the file while it is read.
            using var stream = new FileStream(lockPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var reader = new StreamReader(stream);
            return reader.ReadToEnd();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>Whether <paramref name="token" /> was published by this client process.</summary>
    /// <param name="token">A token read from a lock file.</param>
    public static bool IsOwnToken(string token) => token.StartsWith(_processToken + ":", StringComparison.Ordinal);
}
