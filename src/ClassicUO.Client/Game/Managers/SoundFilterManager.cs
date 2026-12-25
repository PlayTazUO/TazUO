using System.Collections.Generic;
using System.Text.Json.Serialization;
using ClassicUO.Configuration;

namespace ClassicUO.Game.Managers
{
    public class SoundFilterManager
    {
        private static readonly HashSet<int> _emptyFilters = new();

        public static SoundFilterManager Instance { get; } = new SoundFilterManager();

        public HashSet<int> FilteredSounds => ProfileManager.GlobalSettings?.FilteredSounds ?? _emptyFilters;

        public HashSet<int> FilteredMusic => ProfileManager.GlobalSettings?.FilteredMusic ?? _emptyFilters;

        public bool AddFilter(int soundId, bool isMusic = false)
        {
            GlobalSettingsSave globalSettings = ProfileManager.GlobalSettings;
            if (globalSettings == null)
                return false;

            HashSet<int> filters = isMusic ? globalSettings.FilteredMusic : globalSettings.FilteredSounds;

            if (!filters.Add(soundId))
                return false;

            globalSettings.NotifyChanged(FilterPropertyName(isMusic));
            return true;
        }

        public void RemoveFilter(int soundId, bool isMusic = false)
        {
            GlobalSettingsSave globalSettings = ProfileManager.GlobalSettings;
            if (globalSettings == null)
                return;

            HashSet<int> filters = isMusic ? globalSettings.FilteredMusic : globalSettings.FilteredSounds;

            if (filters.Remove(soundId))
                globalSettings.NotifyChanged(FilterPropertyName(isMusic));
        }

        public bool IsSoundFiltered(int soundId, bool isMusic = false)
        {
            GlobalSettingsSave globalSettings = ProfileManager.GlobalSettings;
            if (globalSettings == null)
                return false;

            return isMusic
                ? globalSettings.FilteredMusic.Contains(soundId)
                : globalSettings.FilteredSounds.Contains(soundId);
        }

        public void Clear(bool isMusic = false)
        {
            GlobalSettingsSave globalSettings = ProfileManager.GlobalSettings;
            if (globalSettings == null)
                return;

            HashSet<int> filters = isMusic ? globalSettings.FilteredMusic : globalSettings.FilteredSounds;

            if (filters.Count > 0)
            {
                filters.Clear();
                globalSettings.NotifyChanged(FilterPropertyName(isMusic));
            }
        }

        public void Reset(bool isMusic = false)
        {
            GlobalSettingsSave globalSettings = ProfileManager.GlobalSettings;

            if (globalSettings == null)
            {
                return;
            }

            HashSet<int> filters = isMusic ? globalSettings.FilteredMusic : globalSettings.FilteredSounds;

            if (filters.Count > 0)
            {
                filters.Clear();
                globalSettings.NotifyChanged(FilterPropertyName(isMusic));
            }
        }

        private static string FilterPropertyName(bool isMusic) =>
            isMusic ? nameof(GlobalSettingsSave.FilteredMusic) : nameof(GlobalSettingsSave.FilteredSounds);
    }

    [JsonSerializable(typeof(HashSet<int>))]
    [JsonSourceGenerationOptions(
        WriteIndented = false,
        PropertyNamingPolicy = JsonKnownNamingPolicy.Unspecified,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingDefault,
        IgnoreReadOnlyProperties = false,
        IncludeFields = false)]
    public partial class HashSetIntContext : JsonSerializerContext
    {
    }
}
