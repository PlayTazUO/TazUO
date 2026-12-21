#nullable enable

using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using ClassicUO.Game.Managers;
using ClassicUO.Utility.Logging;

namespace ClassicUO.Configuration;

/// <summary>
///     Watches the lock files of the loaded scoped settings with OS file notifications and invokes the
///     registered reload callback when another client publishes a new token. File events only flag a
///     scope as pending; <see cref="ProcessPending" /> reads the token and reloads on the calling (main)
///     thread, so track, untrack and process from the same thread.
/// </summary>
internal sealed class SharedSettingsWatcher : IDisposable
{
    private readonly Dictionary<SettingsScope, Slot> _slots = new();

    /// <summary>
    ///     Starts watching the lock file belonging to <paramref name="settingsFilePath" />, replacing any
    ///     existing watch for <paramref name="scope" />.
    /// </summary>
    /// <param name="scope">The scope being watched, e.g. global, server or account.</param>
    /// <param name="settingsFilePath">The scoped settings file whose lock file to watch.</param>
    /// <param name="onExternalChange">
    ///     Invoked on the processing thread when another client publishes an update. Returns true when
    ///     the update was applied; false keeps the token pending for a later retry.
    /// </param>
    public void Track(SettingsScope scope, string settingsFilePath, Func<bool> onExternalChange)
    {
        if (_slots.Remove(scope, out Slot? previous))
            previous.Dispose();

        string? token = SharedSettingsLock.Read(settingsFilePath);
        var slot = new Slot(settingsFilePath, token, onExternalChange);
        _slots[scope] = slot;
        slot.Start();
    }

    /// <summary>Stops watching <paramref name="scope" />, if it was being watched.</summary>
    /// <param name="scope">The scope to stop watching.</param>
    public void Untrack(SettingsScope scope)
    {
        if (_slots.Remove(scope, out Slot? slot))
            slot.Dispose();
    }

    /// <summary>
    ///     Processes scopes flagged by file notifications, invoking the reload callbacks for tokens
    ///     published by another client. Missing or unreadable lock files and this process's own tokens
    ///     are ignored.
    /// </summary>
    public void ProcessPending()
    {
        List<(Slot Slot, string Token)>? changed = null;

        foreach (Slot slot in _slots.Values)
        {
            if (!slot.ConsumePending())
                continue;

            string? token = SharedSettingsLock.Read(slot.SettingsFilePath);

            if (string.IsNullOrEmpty(token) || string.Equals(token, slot.LastToken, StringComparison.Ordinal))
                continue;

            if (SharedSettingsLock.IsOwnToken(token))
            {
                slot.LastToken = token;
                continue;
            }

            (changed ??= new List<(Slot, string)>()).Add((slot, token));
        }

        if (changed == null)
            return;

        foreach ((Slot slot, string token) in changed)
        {
            bool applied;

            try
            {
                applied = slot.OnExternalChange();
            }
            catch (Exception e)
            {
                Log.Error($"Failed to reload shared settings for '{slot.SettingsFilePath}': {e}");
                applied = false;
            }

            if (applied)
                slot.LastToken = token;
            else
                slot.MarkPending();
        }
    }

    /// <summary>Stops watching all scopes and releases their file watchers.</summary>
    public void Dispose()
    {
        foreach (Slot slot in _slots.Values)
            slot.Dispose();

        _slots.Clear();
    }

    private sealed class Slot : IDisposable
    {
        private FileSystemWatcher? _watcher;
        private int _pending;

        public Slot(string settingsFilePath, string? lastToken, Func<bool> onExternalChange)
        {
            SettingsFilePath = settingsFilePath;
            LastToken = lastToken;
            OnExternalChange = onExternalChange;
        }

        public string SettingsFilePath { get; }
        public string? LastToken { get; set; }
        public Func<bool> OnExternalChange { get; }

        public void Start()
        {
            string lockPath = SharedSettingsLock.GetLockPath(SettingsFilePath);
            string? directory = Path.GetDirectoryName(lockPath);

            if (string.IsNullOrEmpty(directory))
                return;

            try
            {
                Directory.CreateDirectory(directory);

                _watcher = new FileSystemWatcher(directory, SharedSettingsLock.LockFileName)
                {
                    NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite | NotifyFilters.Size | NotifyFilters.CreationTime,
                    IncludeSubdirectories = false
                };

                _watcher.Changed += OnChanged;
                _watcher.Created += OnChanged;
                _watcher.Deleted += OnChanged;
                _watcher.Renamed += OnRenamed;
                _watcher.Error += OnError;
                _watcher.EnableRaisingEvents = true;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException)
            {
                Log.Warn($"Failed to watch shared settings lock for '{SettingsFilePath}': {e.Message}");
                DisposeWatcher();
            }
        }

        public bool ConsumePending() => Interlocked.Exchange(ref _pending, 0) != 0;

        public void MarkPending() => Interlocked.Exchange(ref _pending, 1);

        private void OnChanged(object sender, FileSystemEventArgs e) => MarkPending();

        private void OnRenamed(object sender, RenamedEventArgs e) => MarkPending();

        private void OnError(object sender, ErrorEventArgs e)
        {
            Log.Warn($"Shared settings watcher error for '{SettingsFilePath}': {e.GetException().Message}");
            MarkPending();
        }

        public void Dispose() => DisposeWatcher();

        private void DisposeWatcher()
        {
            FileSystemWatcher? watcher = _watcher;
            _watcher = null;

            if (watcher == null)
                return;

            watcher.EnableRaisingEvents = false;
            watcher.Changed -= OnChanged;
            watcher.Created -= OnChanged;
            watcher.Deleted -= OnChanged;
            watcher.Renamed -= OnRenamed;
            watcher.Error -= OnError;
            watcher.Dispose();
        }
    }
}
