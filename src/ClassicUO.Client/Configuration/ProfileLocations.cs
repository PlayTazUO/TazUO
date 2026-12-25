#nullable enable

using System;
using System.Collections.Generic;
using System.IO;
using ClassicUO.IO;
using ClassicUO.Utility;
using ClassicUO.Utility.Logging;

namespace ClassicUO.Configuration;

/// <summary>A character folder under the profiles root, split into its account/server/character segments.</summary>
/// <param name="Path">The full path of the character folder.</param>
/// <param name="AccountName">The account folder name.</param>
/// <param name="ServerName">The server folder name.</param>
/// <param name="CharacterName">The character folder name.</param>
internal readonly record struct ProfileFolder(string Path, string AccountName, string ServerName, string CharacterName);

/// <summary>The readable character folders found under the profiles root, plus how many folders failed to enumerate.</summary>
/// <param name="Folders">The character folders that could be enumerated.</param>
/// <param name="FailedDirectoryCount">Number of directories that could not be enumerated.</param>
internal readonly record struct ProfileEnumeration(List<ProfileFolder> Folders, int FailedDirectoryCount);

/// <summary>
/// Enumerates and matches the <c>&lt;account&gt;/&lt;server&gt;/&lt;character&gt;</c> folders under
/// <see cref="ProfileManager.RootPath"/> so profile management UI and targeted propagation agree on layout.
/// </summary>
internal static class ProfileLocations
{
    /// <summary>File name of a character's saved profile.</summary>
    public const string ProfileFileName = "profile.json";

    /// <summary>File name of the default profile template.</summary>
    public const string DefaultFileName = "default.json";

    /// <summary>Enumerates every readable character folder under <paramref name="rootPath"/> in stable order.</summary>
    /// <param name="rootPath">The profiles root folder.</param>
    /// <returns>The readable folders and the count of directories that could not be read.</returns>
    public static ProfileEnumeration Enumerate(string rootPath)
    {
        var folders = new List<ProfileFolder>();

        if (string.IsNullOrWhiteSpace(rootPath))
            return new ProfileEnumeration(folders, 0);

        int failedDirectories = 0;
        string[] accounts = GetDirectories(rootPath, ref failedDirectories);

        if (accounts.Length == 0 && failedDirectories == 0)
            return new ProfileEnumeration(folders, 0);

        foreach (string account in accounts)
        foreach (string server in GetDirectories(account, ref failedDirectories))
        foreach (string character in GetDirectories(server, ref failedDirectories))
        {
            folders.Add(
                new ProfileFolder(
                    character,
                    Path.GetFileName(account),
                    Path.GetFileName(server),
                    Path.GetFileName(character)
                )
            );
        }

        return new ProfileEnumeration(folders, failedDirectories);
    }

    /// <summary>Whether a profile folder edge equals a raw profile name after the same sanitization Load applies.</summary>
    /// <param name="folderName">The folder segment on disk.</param>
    /// <param name="profileValue">The raw profile account, server, or character name.</param>
    /// <returns><see langword="true"/> when they name the same folder.</returns>
    public static bool SegmentMatches(string folderName, string profileValue)
    {
        string sanitized = FileSystemHelper.RemoveInvalidChars((profileValue ?? string.Empty).Trim());

        StringComparison comparison = CUOEnviroment.IsUnix
            ? StringComparison.Ordinal
            : StringComparison.OrdinalIgnoreCase;

        return string.Equals(folderName, sanitized, comparison);
    }

    /// <summary>Whether a profile folder sits on the same server as the current profile.</summary>
    /// <param name="folder">The candidate folder.</param>
    /// <param name="currentProfile">The loaded profile.</param>
    public static bool IsSameServer(ProfileFolder folder, Profile currentProfile) =>
        SegmentMatches(folder.ServerName, currentProfile.ServerName);

    /// <summary>Whether a profile folder sits under the same account and server as the current profile.</summary>
    /// <param name="folder">The candidate folder.</param>
    /// <param name="currentProfile">The loaded profile.</param>
    public static bool IsSameAccountAndServer(ProfileFolder folder, Profile currentProfile) =>
        SegmentMatches(folder.AccountName, currentProfile.Username)
        && SegmentMatches(folder.ServerName, currentProfile.ServerName);

    /// <summary>
    /// Whether <paramref name="folder"/> is the currently loaded character's folder, compared by full
    /// path when available and otherwise by its three folder segments.
    /// </summary>
    /// <param name="folder">The candidate folder.</param>
    /// <param name="currentProfile">The loaded profile.</param>
    /// <param name="currentProfileFolder">The loaded profile's folder, when known.</param>
    public static bool IsCurrent(ProfileFolder folder, Profile currentProfile, string? currentProfileFolder)
    {
        if (!string.IsNullOrEmpty(currentProfileFolder))
            return PathEquals(folder.Path, currentProfileFolder);

        return SegmentMatches(folder.AccountName, currentProfile.Username)
            && SegmentMatches(folder.ServerName, currentProfile.ServerName)
            && SegmentMatches(folder.CharacterName, currentProfile.CharacterName);
    }

    private static string[] GetDirectories(string path, ref int failedDirectories)
    {
        try
        {
            string[] directories = Directory.GetDirectories(path);
            Array.Sort(directories, StringComparer.Ordinal);
            return directories;
        }
        catch (DirectoryNotFoundException)
        {
            return Array.Empty<string>();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Log.Warn($"Could not enumerate profile folder '{path}': {e.Message}");
            failedDirectories++;
            return Array.Empty<string>();
        }
    }

    private static bool PathEquals(string left, string right)
    {
        StringComparison comparison = CUOEnviroment.IsUnix
            ? StringComparison.Ordinal
            : StringComparison.OrdinalIgnoreCase;

        return string.Equals(
            Path.TrimEndingDirectorySeparator(Path.GetFullPath(left)),
            Path.TrimEndingDirectorySeparator(Path.GetFullPath(right)),
            comparison
        );
    }
}
