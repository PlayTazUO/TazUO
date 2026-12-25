#nullable enable

using System;
using System.Collections.Generic;
using System.IO;
using ClassicUO.IO;
using ClassicUO.Utility;

namespace ClassicUO.Configuration;

/// <summary>A character folder under the profiles root, split into its account/server/character segments.</summary>
/// <param name="Path">The full path of the character folder.</param>
/// <param name="AccountName">The account folder name.</param>
/// <param name="ServerName">The server folder name.</param>
/// <param name="CharacterName">The character folder name.</param>
internal readonly record struct ProfileFolder(string Path, string AccountName, string ServerName, string CharacterName);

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

    /// <summary>Enumerates every character folder under <paramref name="rootPath"/> in stable order.</summary>
    /// <param name="rootPath">The profiles root folder.</param>
    /// <returns>All character folders, empty when the root does not exist.</returns>
    public static List<ProfileFolder> Enumerate(string rootPath)
    {
        var folders = new List<ProfileFolder>();

        if (string.IsNullOrWhiteSpace(rootPath) || !Directory.Exists(rootPath))
            return folders;

        string[] accounts = Directory.GetDirectories(rootPath);
        Array.Sort(accounts, StringComparer.Ordinal);

        foreach (string account in accounts)
        {
            string[] servers = Directory.GetDirectories(account);
            Array.Sort(servers, StringComparer.Ordinal);

            foreach (string server in servers)
            {
                string[] characters = Directory.GetDirectories(server);
                Array.Sort(characters, StringComparer.Ordinal);

                foreach (string character in characters)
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
            }
        }

        return folders;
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
