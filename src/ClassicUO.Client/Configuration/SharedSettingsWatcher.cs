#nullable enable

using System;
using System.Collections.Generic;
using ClassicUO.Game.Managers;
using ClassicUO.Utility.Logging;

namespace ClassicUO.Configuration;

/// <summary>
///     Polls the lock files of the loaded scoped settings and invokes the registered reload callback when
///     another client has published a new token. Not thread-safe by design: track, untrack and poll from
///     the same (main) thread.
/// </summary>
internal sealed class SharedSettingsWatcher
{
    private readonly Dictionary<SettingsScope, Slot> _slots = new();

    /// <summary>
    ///     Starts watching the lock file belonging to <paramref name="settingsFilePath" />, replacing any
    ///     existing watch for <paramref name="scope" />.
    /// </summary>
    /// <param name="scope">The scope being watched, e.g. global, server or account.</param>
    /// <param name="settingsFilePath">The scoped settings file whose lock file to watch.</param>
    /// <param name="onExternalChange">Invoked on the polling thread when another client publishes an update.</param>
    public void Track(SettingsScope scope, string settingsFilePath, Action onExternalChange)
    {
        string? token = SharedSettingsLock.Read(settingsFilePath);
        _slots[scope] = new Slot(settingsFilePath, token, onExternalChange);
    }

    /// <summary>Stops watching <paramref name="scope" />, if it was being watched.</summary>
    /// <param name="scope">The scope to stop watching.</param>
    public void Untrack(SettingsScope scope) => _slots.Remove(scope);

    /// <summary>
    ///     Checks each watched lock file once, invoking the reload callbacks for tokens published by another
    ///     client. A missing or unreadable lock file and this process's own tokens are ignored.
    /// </summary>
    public void Poll()
    {
        List<(Slot Slot, string Token)>? changed = null;

        foreach (Slot slot in _slots.Values)
        {
            string? token = SharedSettingsLock.Read(slot.SettingsFilePath);

            if (string.IsNullOrEmpty(token) || string.Equals(token, slot.LastToken, StringComparison.Ordinal))
                continue;

            slot.LastToken = token;

            if (SharedSettingsLock.IsOwnToken(token))
                continue;

            (changed ??= new List<(Slot, string)>()).Add((slot, token));
        }

        if (changed == null)
            return;

        foreach ((Slot slot, _) in changed)
        {
            try
            {
                slot.OnExternalChange();
            }
            catch (Exception e)
            {
                Log.Error($"Failed to reload shared settings for '{slot.SettingsFilePath}': {e}");
            }
        }
    }

    private sealed class Slot
    {
        public Slot(string settingsFilePath, string? lastToken, Action onExternalChange)
        {
            SettingsFilePath = settingsFilePath;
            LastToken = lastToken;
            OnExternalChange = onExternalChange;
        }

        public string SettingsFilePath { get; }
        public string? LastToken { get; set; }
        public Action OnExternalChange { get; }
    }
}
