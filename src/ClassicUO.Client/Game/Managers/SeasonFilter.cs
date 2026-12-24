using System.Collections.Generic;
using ClassicUO.Configuration;

namespace ClassicUO.Game.Managers
{
    public class SeasonFilter
    {
        private static readonly Dictionary<Season, Season> _emptyFilters = new();

        public static SeasonFilter Instance { get; } = new SeasonFilter();

        public Dictionary<Season, Season> Filters => ProfileManager.AccountSettings?.SeasonFilters ?? _emptyFilters;

        public Season ApplyFilter(Season incoming)
        {
            if (Filters.TryGetValue(incoming, out Season replacement)) return replacement;

            return incoming;
        }

        public void SetFilter(Season from, Season to)
        {
            AccountSettingsSave accountSettings = ProfileManager.AccountSettings;
            if (accountSettings == null)
                return;

            accountSettings.SeasonFilters[from] = to;
            accountSettings.NotifyChanged(nameof(AccountSettingsSave.SeasonFilters));

            if (World.Instance != null && World.Instance.RealSeason == from) World.Instance.ChangeSeason(to);
        }

        public void RemoveFilter(Season from)
        {
            AccountSettingsSave accountSettings = ProfileManager.AccountSettings;
            if (accountSettings == null)
                return;

            if (accountSettings.SeasonFilters.Remove(from))
                accountSettings.NotifyChanged(nameof(AccountSettingsSave.SeasonFilters));
        }

        public void Clear()
        {
            AccountSettingsSave accountSettings = ProfileManager.AccountSettings;
            if (accountSettings == null)
                return;

            if (accountSettings.SeasonFilters.Count > 0)
            {
                accountSettings.SeasonFilters.Clear();
                accountSettings.NotifyChanged(nameof(AccountSettingsSave.SeasonFilters));
            }
        }
    }
}
