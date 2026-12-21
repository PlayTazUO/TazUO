using System;
using System.ComponentModel;
using System.IO;
using System.Text.Json.Serialization;
using System.Threading;
using System.Text.Json.Serialization.Metadata;
using ClassicUO.Configuration;
using ClassicUO.Game;
using ClassicUO.Game.Managers;
using ClassicUO.UnitTests.Fixtures;
using FluentAssertions;
using Xunit;

namespace ClassicUO.UnitTests.Configuration;

/// <summary>
/// Covers the shared lock file that announces updates to the global/server/account settings files and
/// the watcher that turns another client's token into a reload.
/// </summary>
[Collection(CorruptFileReportCollection.Name)]
public class SharedSettingsLockTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), $"shared-settings-lock-tests-{Guid.NewGuid():N}");

    [Fact]
    public void Saving_A_Shared_Settings_File_Publishes_A_Lock_Token()
    {
        Directory.CreateDirectory(_directory);
        SharedNotifySave save = SharedNotifySave.LoadFromPath(FilePath);

        save.Value = "first";
        save.Save();

        string firstToken = SharedSettingsLock.Read(FilePath);
        firstToken.Should().NotBeNullOrEmpty();
        SharedSettingsLock.IsOwnToken(firstToken).Should().BeTrue();

        save.Value = "second";
        save.Save();

        string secondToken = SharedSettingsLock.Read(FilePath);
        secondToken.Should().NotBe(firstToken);
    }

    [Fact]
    public void A_Save_That_Is_Not_Shared_Publishes_No_Lock_Token()
    {
        Directory.CreateDirectory(_directory);
        UnsharedNotifySave save = UnsharedNotifySave.LoadFromPath(FilePath);

        save.Value = "local only";
        save.Save();

        File.Exists(SharedSettingsLock.GetLockPath(FilePath)).Should().BeFalse();
    }

    [Fact]
    public void Loading_A_Missing_Shared_File_Publishes_A_Lock_Token()
    {
        Directory.CreateDirectory(_directory);
        string filePath = Path.Combine(_directory, SharedFreshDefaultsSave.TestFileName);

        SharedFreshDefaultsSave.LoadFromPath(filePath);

        File.Exists(filePath).Should().BeTrue();
        string token = SharedSettingsLock.Read(filePath);
        token.Should().NotBeNullOrEmpty();
        SharedSettingsLock.IsOwnToken(token).Should().BeTrue();
    }

    [Fact]
    public void Loading_An_Existing_Shared_File_Publishes_No_Lock_Token()
    {
        Directory.CreateDirectory(_directory);
        string filePath = Path.Combine(_directory, SharedFreshDefaultsSave.TestFileName);
        File.WriteAllText(filePath, """{"Value":"loaded"}""");

        SharedFreshDefaultsSave loaded = SharedFreshDefaultsSave.LoadFromPath(filePath);

        loaded.Value.Should().Be("loaded");
        File.Exists(SharedSettingsLock.GetLockPath(filePath)).Should().BeFalse();
        loaded.StopAutoSave();
    }

    [Fact]
    public void A_Failed_Shared_Write_Publishes_No_Lock_Token()
    {
        Directory.CreateDirectory(_directory);
        string blocker = Path.Combine(_directory, "blocked");
        File.WriteAllText(blocker, string.Empty);
        string filePath = Path.Combine(blocker, SharedNotifySave.TestFileName);

        SharedNotifySave save = SharedNotifySave.LoadFromPath(filePath);
        save.Value = "cannot write";
        save.Save();

        File.Exists(filePath).Should().BeFalse();
        File.Exists(SharedSettingsLock.GetLockPath(filePath)).Should().BeFalse();
        save.StopAutoSave();
    }

    [Fact]
    public void A_Watcher_Ignores_Its_Own_Processes_Token()
    {
        Directory.CreateDirectory(_directory);
        using var watcher = new SharedSettingsWatcher();
        int reloads = 0;
        watcher.Track(SettingsScope.Global, FilePath, () => { reloads++; return true; });

        SharedNotifySave save = SharedNotifySave.LoadFromPath(FilePath);
        save.Value = "mine";
        save.Save();

        Thread.Sleep(100);
        watcher.ProcessPending();

        reloads.Should().Be(0);
    }

    [Fact]
    public void A_Watcher_Reloads_Once_Per_Foreign_Token()
    {
        Directory.CreateDirectory(_directory);
        using var watcher = new SharedSettingsWatcher();
        int reloads = 0;
        watcher.Track(SettingsScope.Global, FilePath, () => { reloads++; return true; });

        WriteForeignToken("foreign-client:first");
        PumpUntil(watcher, () => reloads == 1).Should().BeTrue();

        // Processing again without a new token does nothing.
        watcher.ProcessPending();
        reloads.Should().Be(1);

        WriteForeignToken("foreign-client:second");
        PumpUntil(watcher, () => reloads == 2).Should().BeTrue();
    }

    [Fact]
    public void An_Untracked_Scope_Stops_Reloading()
    {
        Directory.CreateDirectory(_directory);
        using var watcher = new SharedSettingsWatcher();
        int reloads = 0;
        watcher.Track(SettingsScope.Server, FilePath, () => { reloads++; return true; });
        watcher.Untrack(SettingsScope.Server);

        WriteForeignToken("foreign-client:first");
        Thread.Sleep(100);
        watcher.ProcessPending();

        reloads.Should().Be(0);
    }

    [Fact]
    public void A_Missing_Lock_File_Does_Not_Trigger_A_Reload()
    {
        Directory.CreateDirectory(_directory);
        WriteForeignToken("foreign-client:first");

        using var watcher = new SharedSettingsWatcher();
        int reloads = 0;
        watcher.Track(SettingsScope.Account, FilePath, () => { reloads++; return true; });

        File.Delete(SharedSettingsLock.GetLockPath(FilePath));
        Thread.Sleep(100);
        watcher.ProcessPending();

        reloads.Should().Be(0);
    }

    [Fact]
    public void A_Failed_Reload_Is_Retried_Until_It_Succeeds()
    {
        Directory.CreateDirectory(_directory);
        using var watcher = new SharedSettingsWatcher();
        int attempts = 0;
        watcher.Track(
            SettingsScope.Global,
            FilePath,
            () =>
            {
                attempts++;
                return attempts >= 2;
            }
        );

        WriteForeignToken("foreign-client:first");
        PumpUntil(watcher, () => attempts == 2).Should().BeTrue();

        watcher.ProcessPending();
        attempts.Should().Be(2);
    }

    [Fact]
    public void A_Live_Load_Failure_Leaves_The_Main_File_And_Backups_Alone()
    {
        Directory.CreateDirectory(_directory);
        string filePath = Path.Combine(_directory, SharedFreshDefaultsSave.TestFileName);
        const string broken = "{ not json";
        File.WriteAllText(filePath, broken);

        string backupDirectory = Path.Combine(_directory, Constants.BACKUP_FOLDER);
        Directory.CreateDirectory(backupDirectory);
        string backup = Path.Combine(backupDirectory, $"{SharedFreshDefaultsSave.TestFileName}.1");
        File.WriteAllText(backup, """{"Value":"old"}""");

        SharedFreshDefaultsSave.TryLoadLiveFromPath(filePath, out SharedFreshDefaultsSave loaded).Should().BeFalse();

        loaded.Should().BeNull();
        File.ReadAllText(filePath).Should().Be(broken);
        File.ReadAllText(backup).Should().Be("""{"Value":"old"}""");
        File.Exists(SharedSettingsLock.GetLockPath(filePath)).Should().BeFalse();
    }

    private static bool PumpUntil(SharedSettingsWatcher watcher, Func<bool> condition, int timeoutMs = 2000) =>
        SpinWait.SpinUntil(
            () =>
            {
                watcher.ProcessPending();
                return condition();
            },
            timeoutMs
        );

    [Fact]
    public void A_Property_Change_Is_Auto_Saved_After_The_Debounce_Delay()
    {
        Directory.CreateDirectory(_directory);
        SharedNotifySave save = SharedNotifySave.LoadFromPath(FilePath);

        save.Value = "changed";
        File.Exists(FilePath).Should().BeFalse();

        SpinWait.SpinUntil(
            () =>
            {
                save.UpdateAutoSave();
                return File.Exists(FilePath);
            },
            2000
        ).Should().BeTrue();

        File.ReadAllText(FilePath).Should().Contain("changed");
        SharedSettingsLock.Read(FilePath).Should().NotBeNullOrEmpty();
        save.StopAutoSave();
    }

    [Fact]
    public void Another_Property_Change_Restarts_The_Debounce()
    {
        Directory.CreateDirectory(_directory);
        SharedNotifySave save = SharedNotifySave.LoadFromPath(FilePath);

        save.Value = "first";
        Thread.Sleep(50);
        save.Value = "second";

        SpinWait.SpinUntil(
            () =>
            {
                save.UpdateAutoSave();
                return File.Exists(FilePath);
            },
            2000
        ).Should().BeTrue();

        File.ReadAllText(FilePath).Should().Contain("second");

        string backup = Path.Combine(save.BackupDirectory, $"{SharedNotifySave.TestFileName}.1");
        File.Exists(backup).Should().BeFalse();
        save.StopAutoSave();
    }

    [Fact]
    public void An_Explicit_Save_Clears_The_Pending_Auto_Save()
    {
        Directory.CreateDirectory(_directory);
        SharedNotifySave save = SharedNotifySave.LoadFromPath(FilePath);

        save.Value = "explicit";
        save.Save();
        Thread.Sleep(SharedNotifySave.TestAutoSaveDebounceMs + 100);
        save.UpdateAutoSave();

        string backup = Path.Combine(save.BackupDirectory, $"{SharedNotifySave.TestFileName}.1");
        File.Exists(backup).Should().BeFalse();
        save.StopAutoSave();
    }

    private string FilePath => Path.Combine(_directory, SharedNotifySave.TestFileName);

    private void WriteForeignToken(string token)
    {
        Directory.CreateDirectory(_directory);
        File.WriteAllText(SharedSettingsLock.GetLockPath(FilePath), token);
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_directory))
                Directory.Delete(_directory, recursive: true);
        }
        catch
        {
            // Best-effort cleanup for test isolation.
        }
    }
}

internal sealed class SharedNotifySave : JsonSave<SharedNotifySave>, INotifyPropertyChanged, ISharedSettingsSave
{
    public const string TestFileName = "shared_notify_save.json";
    public const int TestAutoSaveDebounceMs = 250;

    public string Value { get; set => SetProperty(ref field, value); }

    protected override int AutoSaveDebounceMs => TestAutoSaveDebounceMs;

    protected override SettingsScope Scope => SettingsScope.Global;

    protected override string FileName => TestFileName;

    protected override JsonTypeInfo<SharedNotifySave> TypeInfo => SharedNotifySaveJsonContext.Default.SharedNotifySave;

    protected override bool PersistFreshDefaults => false;

    public static SharedNotifySave LoadFromPath(string filePath) => LoadFrom(filePath);
}

internal sealed class UnsharedNotifySave : JsonSave<UnsharedNotifySave>, INotifyPropertyChanged
{
    public const string TestFileName = "unshared_notify_save.json";

    public string Value { get; set => SetProperty(ref field, value); }

    protected override SettingsScope Scope => SettingsScope.Global;

    protected override string FileName => TestFileName;

    protected override JsonTypeInfo<UnsharedNotifySave> TypeInfo => UnsharedNotifySaveJsonContext.Default.UnsharedNotifySave;

    protected override bool PersistFreshDefaults => false;

    public static UnsharedNotifySave LoadFromPath(string filePath) => LoadFrom(filePath);
}

internal sealed class SharedFreshDefaultsSave : JsonSave<SharedFreshDefaultsSave>, INotifyPropertyChanged, ISharedSettingsSave
{
    public const string TestFileName = "shared_fresh_save.json";

    public string Value { get => field; set => SetProperty(ref field, value); }

    protected override SettingsScope Scope => SettingsScope.Global;

    protected override string FileName => TestFileName;

    protected override JsonTypeInfo<SharedFreshDefaultsSave> TypeInfo => SharedFreshDefaultsSaveJsonContext.Default.SharedFreshDefaultsSave;

    public static SharedFreshDefaultsSave LoadFromPath(string filePath) => LoadFrom(filePath);

    public static bool TryLoadLiveFromPath(string filePath, out SharedFreshDefaultsSave result) => TryLoadLive(filePath, out result);
}

[JsonSerializable(typeof(SharedNotifySave))]
internal sealed partial class SharedNotifySaveJsonContext : JsonSerializerContext { }

[JsonSerializable(typeof(UnsharedNotifySave))]
internal sealed partial class UnsharedNotifySaveJsonContext : JsonSerializerContext { }

[JsonSerializable(typeof(SharedFreshDefaultsSave))]
internal sealed partial class SharedFreshDefaultsSaveJsonContext : JsonSerializerContext { }
