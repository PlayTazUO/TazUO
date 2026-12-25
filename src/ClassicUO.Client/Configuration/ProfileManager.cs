// SPDX-License-Identifier: BSD-2-Clause

using System;
using System.ComponentModel;
using System.IO;
using ClassicUO.Game;
using ClassicUO.Game.Managers;
using ClassicUO.Game.UI.Gumps.GridHighLight;
using ClassicUO.Utility;
using ClassicUO.Utility.Logging;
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

        private static readonly SharedSettingsWatcher _sharedSettingsWatcher = new();
        private static ProfileSessionLock _profileSessionLock;
        private static string _profileSessionLockPath;

        static ProfileManager()
        {
            AppDomain.CurrentDomain.ProcessExit += (_, _) => ReleaseProfileSessionLock();
        }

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

                // Notify that the profile itself has changed (as opposed to a profile 'setting')
                CurrentProfileChanged?.Invoke(null, EventArgs.Empty);
            }
        }

        private static void ReleaseProfileSessionLock()
        {
            _profileSessionLock?.Dispose();
            _profileSessionLock = null;
            _profileSessionLockPath = null;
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
        /// Writes due debounced saves and processes lock-file notifications from other clients.
        /// Call from the main game loop.
        /// </summary>
        public static void UpdateSharedSettings()
        {
            GlobalSettings?.UpdateAutoSave();
            ServerSettings?.UpdateAutoSave();
            AccountSettings?.UpdateAutoSave();
            _sharedSettingsWatcher.ProcessPending();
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
            string fullPath = Path.GetFullPath(fileToLoad);

            string previousProfilePath = ProfilePath;
            ProfileSessionLock previousLock = _profileSessionLock;
            string previousLockPath = _profileSessionLockPath;
            ProfileSessionLock newLock = AcquireProfileSessionLock(
                fileToLoad,
                fullPath,
                previousLock,
                previousLockPath
            );
            bool acquiredNewLock = !ReferenceEquals(newLock, previousLock);
            Profile loaded = null;

            try
            {
                ProfilePath = path;

                // Load through JsonSave (which recovers from the rotating backups), falling back to the
                // default.json template when the character has no saved profile yet.
                loaded = JsonSave<Profile>.HasSavedCopy(fileToLoad) ? Profile.Load() : NewFromDefault();
                CurrentProfile = loaded;
            }
            catch
            {
                if (ReferenceEquals(CurrentProfile, loaded))
                {
                    if (acquiredNewLock)
                    {
                        previousLock?.Dispose();
                        _profileSessionLock = newLock;
                        _profileSessionLockPath = fullPath;
                    }
                }
                else
                {
                    if (acquiredNewLock)
                        newLock?.Dispose();

                    ProfilePath = previousProfilePath;
                }

                throw;
            }

            if (acquiredNewLock)
            {
                previousLock?.Dispose();
                _profileSessionLock = newLock;
                _profileSessionLockPath = fullPath;
            }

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

        public static Profile NewFromDefault()
        {
            string defaultPath = Path.Combine(RootPath, "default.json");
            Profile loaded = ConfigurationResolver.Load<Profile>(defaultPath, ProfileJsonContext.DefaultToUse.Profile);

            if (loaded != null)
                return loaded;

            return JsonSave<Profile>.TryLoadFromBackups(defaultPath, out Profile recovered) ? recovered : new Profile();
        }

        private static ProfileSessionLock AcquireProfileSessionLock(
            string fileToLoad,
            string fullPath,
            ProfileSessionLock previousLock,
            string previousLockPath
        )
        {
            StringComparison comparison = CUOEnviroment.IsUnix
                ? StringComparison.Ordinal
                : StringComparison.OrdinalIgnoreCase;

            if (previousLock != null && string.Equals(previousLockPath, fullPath, comparison))
                return previousLock;

            ProfileSessionLockOutcome outcome = ProfileSessionLock.Acquire(
                fileToLoad,
                TimeSpan.FromSeconds(2),
                out ProfileSessionLock ownership
            );

            if (outcome != ProfileSessionLockOutcome.Acquired || ownership == null)
            {
                string message = outcome == ProfileSessionLockOutcome.InUse
                    ? TazLang.Get("profile_session_in_use")
                    : TazLang.Get("profile_session_lock_failed");
                Log.Error(message);
                throw new ProfileOwnershipException(message);
            }

            return ownership;
        }

        private static bool ReloadGlobalSettings()
        {
            GlobalSettingsSave previous = GlobalSettings;

            if (previous == null || !GlobalSettingsSave.TryLoadLive(previous.FilePath, out GlobalSettingsSave loaded) || loaded == null)
                return false;

            previous.StopAutoSave();
            GlobalSettings = loaded;
            CrashReporter.RefreshReportingPreference();
            GameActions.Print(TazLang.Get("shared_settings_reloaded_global"), Constants.HUE_SUCCESS);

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

            return true;
        }

        private static bool ReloadServerSettings()
        {
            ServerSettingsSave previous = ServerSettings;

            if (previous == null || !ServerSettingsSave.TryLoadLive(previous.FilePath, out ServerSettingsSave loaded) || loaded == null)
                return false;

            previous.StopAutoSave();
            ServerSettings = loaded;
            GameActions.Print(TazLang.Get("shared_settings_reloaded_server"), Constants.HUE_SUCCESS);
            return true;
        }

        private static bool ReloadAccountSettings()
        {
            AccountSettingsSave previous = AccountSettings;

            if (previous == null || !AccountSettingsSave.TryLoadLive(previous.FilePath, out AccountSettingsSave loaded) || loaded == null)
                return false;

            previous.StopAutoSave();
            AccountSettings = loaded;
            GameActions.Print(TazLang.Get("shared_settings_reloaded_account"), Constants.HUE_SUCCESS);
            return true;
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
            ReleaseProfileSessionLock();
            // Drop profile-scoped caches so edits can't be saved against the previous profile's path.
            GridContainerBandsConfig.Reset();
            // Leaving the world means leaving the server/account too, so persist their scoped settings.
            SaveServerSettings();
            SaveAccountSettings();
        }

        private static void OnCurrentProfilePropertyChanged(object sender, PropertyChangedEventArgs e) => CurrentProfilePropertyChanged?.Invoke(sender, e);
    }
}
