using System.Collections.Generic;
using System.IO;
using ClassicUO.Configuration;
using ClassicUO.Game.Data;
using ClassicUO.Game.UI.MyraWindows.Widgets;
using ClassicUO.Utility;

namespace ClassicUO.Game.UI.MyraWindows.Options.Tabs;

/// <summary>Options tab source for profile management utilities (copy settings to other character profiles)</summary>
public static class ProfileTab
{
    /// <summary>Returns the option fragment with profile-override buttons and transfer helpers</summary>
    internal static IOptionSource GetContent() => GetSection();

    private static OptionFragment GetSection()
    {

        (List<string> allLocations, List<string> sameServerLocations, int failedAll, int failedSameServer) = GetProfileLocations();
        string warning = failedAll > 0
            ? TazLang.Get(
                "mog_tazuo_settingswarningincomplete",
                [allLocations.Count.ToString(), failedAll.ToString()]
            )
            : TazLang.Get("mog_tazuo_settingswarning", [allLocations.Count.ToString()]);

        return OptionsUi.VisualContainer(
            new VisualContainerProps { LabelText = TazLang.Get("mog_tazuo_settingstransfers") },
            Option.Custom(() => new MyraLabel(warning, MyraLabel.TextStyle.P)),
            Option.Button(
                TazLang.Get("mog_tazuo_overrideall", [allLocations.Count.ToString()]),
                () => OverrideAllProfiles(allLocations, failedAll),
                new SearchMetadata(TazLang.Get("mog_tazuo_overrideall"), Keywords: [TazLang.Get("mog_kw_profile"), TazLang.Get("mog_kw_override")])
            ),
            Option.Button(
                TazLang.Get("mog_tazuo_overridesame", [sameServerLocations.Count.ToString()]),
                () => OverrideAllProfiles(sameServerLocations, failedSameServer),
                new SearchMetadata(TazLang.Get("mog_tazuo_overridesame"), Keywords: [TazLang.Get("mog_kw_profile"), TazLang.Get("mog_kw_override")])
            ),
            Option.Button(
                TazLang.Get("mog_tazuo_overrideallmacros", [allLocations.Count.ToString()]),
                () => OverrideAllMacros(allLocations, failedAll),
                new SearchMetadata(TazLang.Get("mog_tazuo_overrideallmacros"), Keywords: [TazLang.Get("mog_kw_override")])
            ),
            Option.Button(
                TazLang.Get("mog_tazuo_setasdefault"),
                SetProfileAsDefault,
                new SearchMetadata(TazLang.Get("mog_tazuo_setasdefault"), Keywords: [TazLang.Get("mog_kw_profile")])
            ),
            Option.Button(
                TazLang.Get("mog_tazuo_setmacrosasdefault"),
                SetMacrosAsDefault,
                new SearchMetadata(TazLang.Get("mog_tazuo_setmacrosasdefault"))
            )
        ).WithSearch(new SearchMetadata(TazLang.Get("mog_tazuo_settingstransfers"), [TazLang.Get("mog_kw_profile")]));
    }

    private static (List<string> All, List<string> SameServer, int FailedAll, int FailedSameServer) GetProfileLocations()
    {
        Profile profile = ProfileManager.CurrentProfile;
        var all = new List<string>();
        var sameServer = new List<string>();
        int failedAll = 0;
        int failedSameServer = 0;

        ProfileEnumeration enumeration = ProfileLocations.Enumerate(ProfileManager.RootPath);

        foreach (ProfileFolder folder in enumeration.Folders)
        {
            if (ProfileLocations.IsCurrent(folder, profile, ProfileManager.ProfilePath))
                continue;

            all.Add(folder.Path);

            if (ProfileLocations.IsSameServer(folder, profile))
                sameServer.Add(folder.Path);
        }

        foreach (ProfileFolderFailure failure in enumeration.Failures)
        {
            failedAll++;

            if (ProfileLocations.AffectsServer(failure, profile))
                failedSameServer++;
        }

        return (all, sameServer, failedAll, failedSameServer);
    }

    private static void OverrideAllProfiles(List<string> locations, int failedDirectories)
    {
        foreach (string location in locations)
            ProfileManager.CurrentProfile.Save(World.Instance, location, false);

        PrintOverrideResult(locations.Count, failedDirectories);
    }

    private static void OverrideAllMacros(List<string> locations, int failedDirectories)
    {
        foreach (string location in locations)
            World.Instance.Macros.Save(Path.Combine(location, "macros.xml"));

        PrintOverrideResult(locations.Count, failedDirectories);
    }

    private static void SetProfileAsDefault()
    {
        ProfileManager.SetProfileAsDefault(ProfileManager.CurrentProfile);
        GameActions.Print(
            World.Instance,
            TazLang.Get("mog_tazuo_setasdefaultsuccess"),
            Constants.HUE_SUCCESS,
            MessageType.System
        );
    }

    private static void SetMacrosAsDefault()
    {
        World.Instance.Macros.Save(Path.Combine(ProfileManager.RootPath, "macros.xml"));
        GameActions.Print(
            World.Instance,
            TazLang.Get("mog_tazuo_setmacrosasdefaultsuccess"),
            Constants.HUE_SUCCESS,
            MessageType.System
        );
    }

    private static void PrintOverrideResult(int count, int failedDirectories)
    {
        if (failedDirectories > 0)
        {
            GameActions.Print(
                World.Instance,
                TazLang.Get(
                    "mog_tazuo_overridesuccessincomplete",
                    [count.ToString(), failedDirectories.ToString()]
                ),
                Constants.HUE_WARN,
                MessageType.System
            );
            return;
        }

        GameActions.Print(
            World.Instance,
            TazLang.Get("mog_tazuo_overridesuccess", [count.ToString()]),
            Constants.HUE_SUCCESS,
            MessageType.System
        );
    }
}
