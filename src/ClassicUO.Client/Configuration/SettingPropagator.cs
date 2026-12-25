#nullable enable

using System;
using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;
using ClassicUO.Game;
using ClassicUO.Utility.Logging;

namespace ClassicUO.Configuration;

/// <summary>Which other profiles receive a single option's value.</summary>
internal enum ProfileApplyTarget
{
    /// <summary>Other characters under the current account and server.</summary>
    Account,

    /// <summary>All characters on the current server.</summary>
    Server,

    /// <summary>Every character under <see cref="ProfileManager.RootPath"/>.</summary>
    All,

    /// <summary>The <c>default.json</c> template used for new characters.</summary>
    Default
}

/// <summary>Per-target counts from one propagation run.</summary>
internal sealed class PropagationResult
{
    /// <summary>Profiles or the default template successfully updated.</summary>
    public int Applied { get; internal set; }

    /// <summary>Character folders skipped because they have no saved <c>profile.json</c>.</summary>
    public int SkippedMissing { get; internal set; }

    /// <summary>Profiles skipped because another client owns their session lock.</summary>
    public int SkippedInUse { get; internal set; }

    /// <summary>Profiles skipped for a corrupt, ahead-of-build, conflicted, or IO failure.</summary>
    public int SkippedFailed { get; internal set; }
}

/// <summary>
/// Applies one profile-backed setting value to other character profiles by patching only that property
/// in each target's <c>profile.json</c>, preserving every other field.
/// </summary>
internal static class SettingPropagator
{
    /// <summary>
    /// Applies <paramref name="value"/> to the targets selected by <paramref name="target"/>, resolving
    /// the current profile and profiles root from <see cref="ProfileManager"/>.
    /// </summary>
    /// <param name="setting">The profile setting to write.</param>
    /// <param name="value">The value captured when the action was chosen.</param>
    /// <param name="target">Which other profiles to update.</param>
    /// <returns>Counts for the targets that were updated or skipped.</returns>
    public static PropagationResult Apply(ProfileSetting setting, object? value, ProfileApplyTarget target)
    {
        Profile current = ProfileManager.CurrentProfile;

        if (current == null)
            return new PropagationResult();

        return Apply(current, ProfileManager.RootPath, ProfileManager.ProfilePath, setting, value, target);
    }

    /// <summary>
    /// Testable overload with explicit profile context and profile root.
    /// </summary>
    /// <param name="currentProfile">The profile whose account/server/character defines the scopes.</param>
    /// <param name="rootPath">The folder containing account/server/character folders and <c>default.json</c>.</param>
    /// <param name="currentProfileFolder">The current character's folder, excluded from targets.</param>
    /// <param name="setting">The profile setting to write.</param>
    /// <param name="value">The value to apply.</param>
    /// <param name="target">Which other profiles to update.</param>
    /// <returns>Counts for the targets that were updated or skipped.</returns>
    public static PropagationResult Apply(
        Profile currentProfile,
        string rootPath,
        string? currentProfileFolder,
        ProfileSetting setting,
        object? value,
        ProfileApplyTarget target
    )
    {
        ArgumentNullException.ThrowIfNull(currentProfile);
        ArgumentNullException.ThrowIfNull(rootPath);
        ArgumentNullException.ThrowIfNull(setting);

        JsonNode? valueNode = setting.SerializeValue(value);
        var result = new PropagationResult();

        if (target == ProfileApplyTarget.Default)
        {
            ApplyToDefault(rootPath, setting, value, valueNode, result);
            return result;
        }

        ProfileEnumeration enumeration = ProfileLocations.Enumerate(rootPath);

        foreach (ProfileFolderFailure failure in enumeration.Failures)
        {
            bool relevant = target switch
            {
                ProfileApplyTarget.Account => ProfileLocations.AffectsAccount(failure, currentProfile),
                ProfileApplyTarget.Server => ProfileLocations.AffectsServer(failure, currentProfile),
                ProfileApplyTarget.All => true,
                _ => false
            };

            if (relevant)
                result.SkippedFailed++;
        }

        foreach (ProfileFolder folder in enumeration.Folders)
        {
            if (ProfileLocations.IsCurrent(folder, currentProfile, currentProfileFolder))
                continue;

            bool inScope = target switch
            {
                ProfileApplyTarget.Account => ProfileLocations.IsSameAccountAndServer(folder, currentProfile),
                ProfileApplyTarget.Server => ProfileLocations.IsSameServer(folder, currentProfile),
                ProfileApplyTarget.All => true,
                _ => false
            };

            if (!inScope)
                continue;

            string profilePath = Path.Combine(folder.Path, ProfileLocations.ProfileFileName);
            ProfileFileState fileState = ProbeProfileFile(profilePath);

            if (fileState == ProfileFileState.Unreadable)
            {
                result.SkippedFailed++;
                continue;
            }

            if (fileState == ProfileFileState.Missing && !JsonSave<Profile>.HasSavedCopy(profilePath))
            {
                result.SkippedMissing++;
                continue;
            }

            ProfileSessionLockOutcome lockOutcome = ProfileSessionLock.TryAcquire(
                profilePath,
                out ProfileSessionLock? ownership
            );

            if (lockOutcome == ProfileSessionLockOutcome.InUse)
            {
                result.SkippedInUse++;
                continue;
            }

            if (lockOutcome != ProfileSessionLockOutcome.Acquired || ownership == null)
            {
                Log.Warn($"Skipping propagation to '{profilePath}': could not lock the profile.");
                result.SkippedFailed++;
                continue;
            }

            using (ownership)
            {
                JsonSave<Profile>.JsonPatchOutcome outcome = JsonSave<Profile>.TryPatchFile(
                    profilePath,
                    document => document[setting.JsonPropertyName] = valueNode?.DeepClone()
                );

                RecordOutcome(outcome, result, profilePath);
            }
        }

        return result;
    }

    /// <summary>
    /// Applies the value and reports the outcome to the player through the chat feed.
    /// </summary>
    /// <param name="setting">The profile setting to write.</param>
    /// <param name="value">The value captured when the action was chosen.</param>
    /// <param name="target">Which other profiles to update.</param>
    public static void ApplyAndReport(ProfileSetting setting, object? value, ProfileApplyTarget target)
    {
        PropagationResult result = Apply(setting, value, target);
        PrintResult(result);
    }

    private static void ApplyToDefault(
        string rootPath,
        ProfileSetting setting,
        object? value,
        JsonNode? valueNode,
        PropagationResult result
    )
    {
        string defaultPath = Path.Combine(rootPath, ProfileLocations.DefaultFileName);

        JsonSave<Profile>.JsonPatchOutcome outcome = JsonSave<Profile>.TryPatchOrCreateFile(
            defaultPath,
            document => document[setting.JsonPropertyName] = valueNode?.DeepClone(),
            () =>
            {
                var profile = new Profile();
                setting.ApplyTo(profile, value);
                return JsonSerializer.Serialize(profile, ProfileJsonContext.DefaultToUse.Profile);
            }
        );

        RecordOutcome(outcome, result, defaultPath);
    }

    private static ProfileFileState ProbeProfileFile(string profilePath)
    {
        try
        {
            FileAttributes attributes = File.GetAttributes(profilePath);
            return (attributes & FileAttributes.Directory) != 0
                ? ProfileFileState.Unreadable
                : ProfileFileState.Present;
        }
        catch (FileNotFoundException)
        {
            return ProfileFileState.Missing;
        }
        catch (DirectoryNotFoundException)
        {
            return ProfileFileState.Missing;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Log.Warn($"Skipping propagation to '{profilePath}': could not read the profile file - {e.Message}");
            return ProfileFileState.Unreadable;
        }
    }

    private static void RecordOutcome(
        JsonSave<Profile>.JsonPatchOutcome outcome,
        PropagationResult result,
        string filePath
    )
    {
        switch (outcome)
        {
            case JsonSave<Profile>.JsonPatchOutcome.Applied:
                result.Applied++;
                break;

            case JsonSave<Profile>.JsonPatchOutcome.Missing:
                result.SkippedMissing++;
                break;

            case JsonSave<Profile>.JsonPatchOutcome.Failed:
            case JsonSave<Profile>.JsonPatchOutcome.Corrupt:
            case JsonSave<Profile>.JsonPatchOutcome.AheadOfThisBuild:
            case JsonSave<Profile>.JsonPatchOutcome.Conflict:
                Log.Warn($"Skipped propagating setting to '{filePath}' ({outcome}).");
                result.SkippedFailed++;
                break;
        }
    }

    private enum ProfileFileState
    {
        Missing,
        Present,
        Unreadable
    }

    private static void PrintResult(PropagationResult result)
    {
        string message;
        ushort hue;

        if (result.Applied == 0 && result.SkippedInUse == 0 && result.SkippedFailed == 0)
        {
            message = TazLang.Get("options_apply_scope_result_none");
            hue = Constants.HUE_WARN;
        }
        else if (result.SkippedInUse > 0 && result.SkippedFailed > 0)
        {
            message = TazLang.Get(
                "options_apply_scope_result_in_use_skipped",
                [result.Applied.ToString(), result.SkippedInUse.ToString(), result.SkippedFailed.ToString()]
            );
            hue = Constants.HUE_WARN;
        }
        else if (result.SkippedInUse > 0)
        {
            message = TazLang.Get(
                "options_apply_scope_result_in_use",
                [result.Applied.ToString(), result.SkippedInUse.ToString()]
            );
            hue = Constants.HUE_WARN;
        }
        else if (result.SkippedFailed > 0)
        {
            message = TazLang.Get(
                "options_apply_scope_result_skipped",
                [result.Applied.ToString(), result.SkippedFailed.ToString()]
            );
            hue = Constants.HUE_WARN;
        }
        else
        {
            message = TazLang.Get("options_apply_scope_result_applied", [result.Applied.ToString()]);
            hue = Constants.HUE_SUCCESS;
        }

        GameActions.Print(message, hue);
    }
}
