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

/// <summary>A directory under the profiles root that could not be enumerated, with the scope segments known so far.</summary>
/// <param name="Path">The directory path that failed to enumerate.</param>
/// <param name="AccountName">The account folder name, or null when the failure was above account level.</param>
/// <param name="ServerName">The server folder name, or null when the failure was above server level.</param>
internal readonly record struct ProfileFolderFailure(string Path, string? AccountName, string? ServerName);

/// <summary>The readable character folders found under the profiles root, plus the directories that failed to enumerate.</summary>
/// <param name="Folders">The character folders that could be enumerated.</param>
/// <param name="Failures">Directories that could not be enumerated.</param>
internal readonly record struct ProfileEnumeration(List<ProfileFolder> Folders, List<ProfileFolderFailure> Failures);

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
        var failures = new List<ProfileFolderFailure>();

        if (string.IsNullOrWhiteSpace(rootPath))
            return new ProfileEnumeration(folders, failures);

        foreach (string account in GetDirectories(rootPath, null, null, failures))
        {
            string accountName = Path.GetFileName(account);

            foreach (string server in GetDirectories(account, accountName, null, failures))
            {
                string serverName = Path.GetFileName(server);

                foreach (string character in GetDirectories(server, accountName, serverName, failures))
                {
                    folders.Add(
                        new ProfileFolder(character, accountName, serverName, Path.GetFileName(character))
                    );
                }
            }
        }

        return new ProfileEnumeration(folders, failures);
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

    /// <summary>Whether an enumeration failure could hide characters selected by the account target.</summary>
    /// <param name="failure">The failed directory.</param>
    /// <param name="currentProfile">The loaded profile.</param>
    public static bool AffectsAccount(ProfileFolderFailure failure, Profile currentProfile) =>
        (failure.AccountName == null || SegmentMatches(failure.AccountName, currentProfile.Username))
        && (failure.ServerName == null || SegmentMatches(failure.ServerName, currentProfile.ServerName));

    /// <summary>Whether an enumeration failure could hide characters selected by the server target.</summary>
    /// <param name="failure">The failed directory.</param>
    /// <param name="currentProfile">The loaded profile.</param>
    public static bool AffectsServer(ProfileFolderFailure failure, Profile currentProfile) =>
        failure.ServerName == null || SegmentMatches(failure.ServerName, currentProfile.ServerName);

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

    private static string[] GetDirectories(
        string path,
        string? accountName,
        string? serverName,
        List<ProfileFolderFailure> failures
    )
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
            failures.Add(new ProfileFolderFailure(path, accountName, serverName));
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
