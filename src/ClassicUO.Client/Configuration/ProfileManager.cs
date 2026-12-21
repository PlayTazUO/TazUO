// SPDX-License-Identifier: BSD-2-Clause

using System;
using System.ComponentModel;
using System.IO;
using ClassicUO.Game;
using ClassicUO.Game.Managers;
using ClassicUO.Game.UI.Gumps.GridHighLight;
using ClassicUO.Utility;
using Microsoft.Xna.Framework;

namespace ClassicUO.Configuration
{
    internal static class ProfileManager
    {
        /// <summary>
        /// Occurs when the current <see cref="Profile"/> has changed.
        /// Currently, this happens only during world creation/destruction, i.e., once per login.
        /// </summary>
        public static event EventHandler CurrentProfileChanged;

        /// <summary>
        /// Occurs when a property of the current <see cref="Profile"/> has changed.
        /// </summary>
        public static event PropertyChangedEventHandler CurrentProfilePropertyChanged;

        private const uint SHARED_SETTINGS_POLL_INTERVAL_MS = 1000;

        private static readonly SharedSettingsWatcher _sharedSettingsWatcher = new();
        private static uint _lastSharedSettingsPoll;

        public static Profile CurrentProfile
        {
            get;
            private set
            {
                if (field == value)
                    return;

                // If we had a profile, unregister the event first
                if (field != null)
                    field.PropertyChanged -= OnCurrentProfilePropertyChanged;

                field = value;

                // Register the event on the new value
                if (field != null)
                    field.PropertyChanged += OnCurrentProfilePropertyChanged;

                // Notify that the profile itself has changed (as opposed to a profile 'setting'
                CurrentProfileChanged?.Invoke(null, EventArgs.Empty);
            }
        }

        public static string ProfilePath { get; private set; }

        /// <summary>Machine-wide settings loaded once at startup.</summary>
        public static GlobalSettingsSave GlobalSettings { get; private set; }

        /// <summary>Settings for the currently selected server. Loaded once the server is known.</summary>
        public static ServerSettingsSave ServerSettings { get; private set; }

        /// <summary>Settings for the currently logged-in account. Loaded once the server and account are known.</summary>
        public static AccountSettingsSave AccountSettings { get; private set; }

        public static void LoadGlobalSettings()
        {
            GlobalSettings?.StopAutoSave();
            GlobalSettings = GlobalSettingsSave.Load();
            _sharedSettingsWatcher.Track(SettingsScope.Global, GlobalSettings.FilePath, ReloadGlobalSettings);

            // The crashreporter caches its opt-out setting, as the global config is nulled
            // during some operations - have to track separately.
            CrashReporter.RefreshReportingPreference();
        }

        /// <summary>
        /// Loads the settings for the currently selected server. The server folder is derived from
        /// <see cref="World.ServerName"/>, so call this after the server has been selected.
        /// </summary>
        public static void LoadServerSettings()
        {
            ServerSettings?.StopAutoSave();
            ServerSettings = ServerSettingsSave.Load();
            _sharedSettingsWatcher.Track(SettingsScope.Server, ServerSettings.FilePath, ReloadServerSettings);
        }

        /// <summary>
        /// Loads the settings for the currently logged-in account. The account folder is nested under the
        /// server folder, so call this once both the server and account are known.
        /// </summary>
        public static void LoadAccountSettings()
        {
            AccountSettings?.StopAutoSave();
            AccountSettings = AccountSettingsSave.Load();
            _sharedSettingsWatcher.Track(SettingsScope.Account, AccountSettings.FilePath, ReloadAccountSettings);
        }

        public static void SaveGlobalSettings()
        {
            GlobalSettings?.Save();

            // Must happen before the instance is dropped, or a crash during shutdown loses the opt-out.
            CrashReporter.RefreshReportingPreference();

            GlobalSettings?.StopAutoSave();
            GlobalSettings = null;
            _sharedSettingsWatcher.Untrack(SettingsScope.Global);
        }

        public static void SaveServerSettings()
        {
            ServerSettings?.Save();
            ServerSettings?.StopAutoSave();
            ServerSettings = null;
            _sharedSettingsWatcher.Untrack(SettingsScope.Server);
        }

        public static void SaveAccountSettings()
        {
            AccountSettings?.Save();
            AccountSettings?.StopAutoSave();
            AccountSettings = null;
            _sharedSettingsWatcher.Untrack(SettingsScope.Account);
        }

        /// <summary>
        /// Writes due debounced saves and reloads scoped settings whose shared lock file shows an
        /// update from another client. Call from the main game loop; lock files are checked at most
        /// once per second.
        /// </summary>
        public static void PollSharedSettings()
        {
            GlobalSettings?.UpdateAutoSave();
            ServerSettings?.UpdateAutoSave();
            AccountSettings?.UpdateAutoSave();

            uint now = Time.Ticks;

            if (unchecked((int)(now - _lastSharedSettingsPoll)) < SHARED_SETTINGS_POLL_INTERVAL_MS)
                return;

            _lastSharedSettingsPoll = now;
            _sharedSettingsWatcher.Poll();
        }

        public static string RootPath
        {
            get
            {
                if (string.IsNullOrEmpty(field))
                {
                    if (string.IsNullOrWhiteSpace(Settings.GlobalSettings.ProfilesPath))
                    {
                        field = Path.Combine(CUOEnviroment.ExecutablePath, "Data", "Profiles");
                    }
                    else
                    {
                        field = Settings.GlobalSettings.ProfilesPath;
                    }
                }

                return field;
            }
        }

        public static void Load(string servername, string username, string charactername, uint serial)
        {
            string path = FileSystemHelper.CreateFolderIfNotExists(RootPath, username.Trim(), servername.Trim(), charactername.Trim());
            string fileToLoad = Path.Combine(path, "profile.json");

            ProfilePath = path;

            // Load through JsonSave (which recovers from the rotating backups), falling back to the
            // default.json template when the character has no saved profile yet.
            CurrentProfile = File.Exists(fileToLoad) ? Profile.Load() : NewFromDefault();

            CurrentProfile.Username = username;
            CurrentProfile.ServerName = servername;
            CurrentProfile.CharacterName = charactername;
            CurrentProfile.Serial = serial;

            // Load (or migrate from the in-profile GridHighlightSetup / legacy per-list storage) the grid highlights.
            if (GridHighlightsConfig.LoadForProfile(ProfilePath, CurrentProfile))
            {
                CurrentProfile.Save();
            }

            // Load (or migrate from the legacy per-list profile storage) the cooldown-bar rules.
            if (CooldownBarsConfig.LoadForProfile(ProfilePath, CurrentProfile))
            {
                CurrentProfile.Save();
            }

            GridContainerBandsConfig.LoadForProfile(ProfilePath);

            // Load the screen overlay effects and their profiles.
            FeatureConfigs.ScreenDecorations.ScreenDecorations.LoadForProfile(ProfilePath);

            TooltipOverridesConfig.Load();

            ValidateFields(CurrentProfile);

            CurrentProfile.AfterLoad();

            Client.Game?.SetVSync(CurrentProfile.EnableVSync);
        }

        public static void SetProfileAsDefault(Profile profile) => profile.SaveAs(RootPath, "default.json");

        public static Profile NewFromDefault() => ConfigurationResolver.Load<Profile>(Path.Combine(RootPath, "default.json"), ProfileJsonContext.DefaultToUse.Profile) ?? new Profile();

        private static void ReloadGlobalSettings()
        {
            GlobalSettingsSave previous = GlobalSettings;

            previous?.StopAutoSave();
            GlobalSettings = GlobalSettingsSave.Load();
            CrashReporter.RefreshReportingPreference();
            GameActions.Print(TazLang.Get("shared_settings_reloaded_global"), Constants.HUE_SUCCESS);

            if (previous == null)
                return;

            if (!string.Equals(previous.UILanguage, GlobalSettings.UILanguage, StringComparison.Ordinal))
                TazLang.Load(GlobalSettings.UILanguage);

            if (Client.Game is { } game)
            {
                if (previous.GlobalScale != GlobalSettings.GlobalScale)
                    game.SetScale(GlobalSettings.GlobalScale);

                if (previous.EnableSound != GlobalSettings.EnableSound || previous.SoundVolume != GlobalSettings.SoundVolume)
                    game.Audio?.UpdateCurrentSoundsVolume();

                if (previous.EnableMusic != GlobalSettings.EnableMusic || previous.MusicVolume != GlobalSettings.MusicVolume)
                    game.Audio?.UpdateCurrentMusicVolume();
            }
        }

        private static void ReloadServerSettings()
        {
            ServerSettings?.StopAutoSave();
            ServerSettings = ServerSettingsSave.Load();
            GameActions.Print(TazLang.Get("shared_settings_reloaded_server"), Constants.HUE_SUCCESS);
        }

        private static void ReloadAccountSettings()
        {
            AccountSettings?.StopAutoSave();
            AccountSettings = AccountSettingsSave.Load();
            GameActions.Print(TazLang.Get("shared_settings_reloaded_account"), Constants.HUE_SUCCESS);
        }

        private static void ValidateFields(Profile profile)
        {
            if (profile == null)
                return;

            if (string.IsNullOrEmpty(profile.ServerName))
                throw new InvalidDataException("The current profile has no stored server name");

            if (string.IsNullOrEmpty(profile.Username))
                throw new InvalidDataException("The current profile has no stored username");

            if (string.IsNullOrEmpty(profile.CharacterName))
                throw new InvalidDataException("The current profile has no stored character name");

            if (profile.WindowClientBounds.X < 600)
                profile.WindowClientBounds = new Point(600, profile.WindowClientBounds.Y);

            if (profile.WindowClientBounds.Y < 480)
                profile.WindowClientBounds = new Point(profile.WindowClientBounds.X, 480);
        }

        public static void UnLoadProfile()
        {
            CurrentProfile = null;
            // Drop profile-scoped caches so edits can't be saved against the previous profile's path.
            GridContainerBandsConfig.Reset();
            // Leaving the world means leaving the server/account too, so persist their scoped settings.
            SaveServerSettings();
            SaveAccountSettings();
        }

        private static void OnCurrentProfilePropertyChanged(object sender, PropertyChangedEventArgs e) => CurrentProfilePropertyChanged?.Invoke(sender, e);
    }
}
