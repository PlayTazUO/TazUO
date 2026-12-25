#nullable enable

using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using System.Threading;
using ClassicUO.Game;
using ClassicUO.IO;
using ClassicUO.IO.Persistency.Migrations;
using ClassicUO.Utility.Debounce;
using ClassicUO.Utility.Logging;

namespace ClassicUO.Configuration;

/// <summary>
///     Base class for JSON save files that live in a scoped location on disk (see
///     <see cref="SettingsScope" /> and <see cref="JsonSaveLocationHelper" />).
///     Provides:
///     <list type="bullet">
///         <item>
///             <description>
///                 <see cref="Save" /> - writes the file atomically and keeps up to
///                 <see cref="MAX_BACKUPS" /> rotating backups in a <c>backups</c> sub-folder.
///             </description>
///         </item>
///         <item>
///             <description>
///                 <see cref="Load" /> - loads the file, falling back through the backups on failure and
///                 finally to defaults, persisted unless <see cref="PersistFreshDefaults" /> says otherwise. An
///                 unreadable main file is copied aside and reported through <see cref="CorruptFileManager" />. The one
///                 exception is a file
///                 written by a newer build, which is left alone and never written to by the instance standing in for
///                 it.
///             </description>
///         </item>
///         <item>
///             <description>
///                 <see cref="MigrationPipeline" /> - optional. Brings an older persisted shape up to
///                 the current one before it binds, and writes the result back.
///             </description>
///         </item>
///     </list>
///     Uses the curiously-recurring-template pattern so <see cref="Load" /> can return the concrete type.
///     Derived types are their own serializable data container and must supply a source-generated
///     <see cref="System.Text.Json.Serialization.Metadata.JsonTypeInfo{T}" /> via <see cref="TypeInfo" />.
/// </summary>
/// <typeparam name="T">The concrete derived save type.</typeparam>
public abstract class JsonSave<T> where T : JsonSave<T>, INotifyPropertyChanged, new()
{
    /// <summary>Raised when a property set through <see cref="SetProperty{TFieldType}" /> changes.</summary>
    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>How many rotating copies of the file are kept beside it.</summary>
    private const int MAX_BACKUPS = 5;

    /// <summary>Quiet period before a shared settings change is auto-saved.</summary>
    private const int SHARED_SETTINGS_AUTO_SAVE_DEBOUNCE_MS = 2000;

    /// <summary>The scope that determines which folder this file is saved in.</summary>
    protected abstract SettingsScope Scope { get; }

    /// <summary>The file name including extension, e.g. <c>"friends.json"</c>.</summary>
    protected abstract string FileName { get; }

    /// <summary>Source-generated JSON metadata used to (de)serialize this save.</summary>
    protected abstract JsonTypeInfo<T> TypeInfo { get; }

    /// <summary>
    ///     Brings this save's persisted shape up to the one <typeparamref name="T" /> binds, run on the raw
    ///     text before it is deserialized. Null - the default - for a save whose shape has never changed.
    ///     <para>
    ///         A save that declares one must carry its version in the document (see
    ///         <see cref="JsonMigrationFormat" />); the migrated text is written back once it has been shown to
    ///         bind, so the migration is paid for once rather than on every load.
    ///     </para>
    /// </summary>
    protected virtual ConfigMigrationPipeline<JsonObject>? MigrationPipeline => null;

    /// <summary>
    ///     Whether a load that found nothing on disk writes its defaults out. False for an opt-in config
    ///     that should stay absent until configured. A file that existed and failed is replaced either way.
    /// </summary>
    /// <remarks>Opt-in system, off by default - an untouched profile keeps no file.</remarks>
    protected virtual bool PersistFreshDefaults => true;

    /// <summary>
    ///     Milliseconds of quiet after a property change before the save is written automatically. Zero
    ///     disables it; shared settings opt in by default.
    /// </summary>
    protected virtual int AutoSaveDebounceMs => this is ISharedSettingsSave ? SHARED_SETTINGS_AUTO_SAVE_DEBOUNCE_MS : 0;

    /// <summary>The directory this file is saved in, resolved from <see cref="Scope" />.</summary>
    [JsonIgnore]
    public string SaveDirectory => JsonSaveLocationHelper.GetScopeDirectory(Scope);

    /// <summary>The full path to the save file.</summary>
    [JsonIgnore]
    public string FilePath => Path.Combine(SaveDirectory, FileName);

    /// <summary>The directory that holds the rotating backups for this file.</summary>
    [JsonIgnore]
    public string BackupDirectory => Path.Combine(SaveDirectory, Constants.BACKUP_FOLDER);

    /// <summary>
    ///     The file this instance was loaded from, when <see cref="LoadFrom" /> named one. Null for an
    ///     instance built in memory or loaded through <see cref="Scope" /> - those keep following the
    ///     scope, which is the point of loading through it.
    /// </summary>
    protected string? SourcePath { get; private set; }

    /// <summary>
    ///     Set on an instance that stands in for a file it must not write over - see
    ///     <see cref="NewLeavingFileIntact" />. Holds for the instance's whole life: the file stays
    ///     unreadable to this build no matter how much later the save comes.
    /// </summary>
    private bool _savesSuppressed;

    /// <summary>Guards the auto-save timer and its due flag.</summary>
    private readonly object _autoSaveGate = new();

    private Debounce? _autoSave;
    private bool _autoSaveDue;

    /// <summary>
    ///     The last-known identity of the file behind <see cref="_fingerprintPath"/>, captured after
    ///     every load and successful save. A later save whose file no longer matches this saw an
    ///     external change and asks before overwriting it.
    /// </summary>
    private FileFingerprint? _fingerprint;
    /// <summary>
    ///     The path <see cref="_fingerprint"/> describes. A Save-As to another path is not compared
    ///     against it.
    /// </summary>
    private string? _fingerprintPath;

    /// <summary>
    ///     How two file paths are compared: case-insensitively on Windows, whose filesystem folds
    ///     case, and case-sensitively on Unix, where differently-cased names are different files.
    /// </summary>
    private static StringComparison PathComparison => CUOEnviroment.IsUnix ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;

    /// <summary>
    ///     Loads the save for type <typeparamref name="T" /> from <see cref="FilePath" />. If the main file is
    ///     missing or unreadable the backups are tried in order; if they all fail a fresh instance is created,
    ///     and written to disk unless <see cref="PersistFreshDefaults" /> says otherwise. A file written by a
    ///     newer build is the exception - see <see cref="MigrationPipeline" />.
    /// </summary>
    public static T Load() => LoadInternal(new T().FilePath, false);

    /// <summary>
    ///     Like <see cref="Load" />, but reads from an explicit path rather than <see cref="FilePath" />.
    ///     The instance is bound to that path, so a later <see cref="Save" /> writes back to the file it
    ///     came from rather than to wherever <see cref="Scope" /> resolves to by then.
    /// </summary>
    protected static T LoadFrom(string filePath) => LoadInternal(filePath, true);

    /// <summary>
    ///     Loads an existing save for a live replacement without falling back to backups or defaults. Any
    ///     read, migration or bind failure returns <c>false</c> and leaves the main file untouched, so the
    ///     caller can keep its current instance and retry when the file becomes readable again.
    /// </summary>
    /// <param name="filePath">The main file to read.</param>
    /// <param name="result">The loaded instance, or null when loading failed.</param>
    /// <returns><c>true</c> when the main file loaded, <c>false</c> otherwise.</returns>
    internal static bool TryLoadLive(string filePath, out T? result)
    {
        var instance = new T();

        using (CrossProcessLock fileLock = instance.AcquireLock(filePath))
        {
            if (!fileLock.Acquired)
            {
                result = null;
                return false;
            }

            LoadOutcome outcome = instance.TryLoad(filePath, true, out result);

            if (outcome != LoadOutcome.Loaded || result == null)
            {
                result = null;
                return false;
            }

            result.SourcePath = filePath;
            result.CaptureFingerprint(filePath);
        }

        result.ClearAutoSave();
        return true;
    }

    /// <summary>
    ///     Saves this instance atomically, rotating the previous version into the backups folder. Writes
    ///     to <see cref="SourcePath" /> where one was bound, and to <see cref="FilePath" /> otherwise.
    ///     <para>
    ///         A no-op on an instance that stands in for a file written by a newer build: those defaults are
    ///         not what the file holds, and writing them would destroy it.
    ///     </para>
    /// </summary>
    public virtual void Save() => SaveTo(SourcePath ?? FilePath);

    /// <summary>
    ///     Like <see cref="Save" />, but writes to an explicit path rather than <see cref="FilePath" />.
    ///     A path other than the one this instance loaded (a Save-As) is written unconditionally.
    /// </summary>
    protected void SaveTo(string filePath) => SaveChecked(filePath, CrossProcessLock.DefaultTimeout);

    /// <summary>
    ///     Patches one already-saved file without loading it into an instance. The write takes the same
    ///     per-file cross-process lock and rotating-backup atomic publish as a normal save, and leaves a
    ///     missing file alone.
    /// </summary>
    /// <param name="filePath">The file to patch.</param>
    /// <param name="patch">Mutates the parsed JSON document in place.</param>
    /// <returns>What became of the patch.</returns>
    internal static JsonPatchOutcome TryPatchFile(string filePath, Action<JsonObject> patch) =>
        PatchFileCore(filePath, patch, null);

    /// <summary>
    ///     Patches an existing file, or creates one from <paramref name="createJson"/> when the file is
    ///     absent. Both paths use the same lock, migration check, conflict check, and atomic publish.
    /// </summary>
    /// <param name="filePath">The file to patch or create.</param>
    /// <param name="patch">Mutates an existing parsed JSON document in place.</param>
    /// <param name="createJson">Builds the complete document when the file does not exist.</param>
    /// <returns>What became of the patch or creation.</returns>
    internal static JsonPatchOutcome TryPatchOrCreateFile(
        string filePath,
        Action<JsonObject> patch,
        Func<string> createJson
    ) => PatchFileCore(filePath, patch, createJson);

    /// <summary>
    ///     Shared implementation of targeted patching. All failures leave the file as it was found.
    /// </summary>
    private static JsonPatchOutcome PatchFileCore(
        string filePath,
        Action<JsonObject> patch,
        Func<string>? createJson
    )
    {
        var instance = new T();

        try
        {
            using (CrossProcessLock fileLock = instance.AcquireLock(filePath))
            {
                if (!fileLock.Acquired)
                    return JsonPatchOutcome.Failed;

                if (!File.Exists(filePath))
                {
                    BackupDocumentOutcome recovery = TryReadBackupDocument(
                        filePath,
                        instance.MigrationPipeline,
                        out JsonObject? recovered
                    );

                    if (recovery == BackupDocumentOutcome.Recovered)
                    {
                        patch(recovered!);
                        string recoveredJson = recovered!.ToJsonString(instance.TypeInfo.Options);

                        if (!instance.TryValidatePatchedJson(filePath, recoveredJson))
                            return JsonPatchOutcome.Corrupt;

                        WriteJson(filePath, recoveredJson);
                        return JsonPatchOutcome.Applied;
                    }

                    if (recovery == BackupDocumentOutcome.AheadOfThisBuild)
                        return JsonPatchOutcome.AheadOfThisBuild;

                    if (recovery == BackupDocumentOutcome.Corrupt || recovery == BackupDocumentOutcome.Failed)
                        return recovery == BackupDocumentOutcome.Failed
                            ? JsonPatchOutcome.Failed
                            : JsonPatchOutcome.Corrupt;

                    if (createJson == null)
                        return JsonPatchOutcome.Missing;

                    string created = createJson();
                    ConfigMigrationPipeline<JsonObject>? createPipeline = instance.MigrationPipeline;

                    if (createPipeline != null)
                        created = createPipeline.Stamp(created);

                    WriteJson(filePath, created);
                    return JsonPatchOutcome.Applied;
                }

                FileFingerprint beforeRead = FileFingerprint.Capture(filePath);
                string original;

                try
                {
                    original = File.ReadAllText(filePath);
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                {
                    Log.Warn($"Failed to read JSON save '{filePath}': {e.Message}");
                    return JsonPatchOutcome.Failed;
                }

                FileFingerprint afterRead = FileFingerprint.Capture(filePath);

                if (beforeRead.DiffersFrom(afterRead))
                    return JsonPatchOutcome.Conflict;

                DocumentStatus status = TryPrepareDocument(
                    filePath,
                    original,
                    instance.MigrationPipeline,
                    out JsonObject? document
                );

                if (status == DocumentStatus.AheadOfThisBuild)
                    return JsonPatchOutcome.AheadOfThisBuild;

                if (status == DocumentStatus.Corrupt || document == null)
                    return JsonPatchOutcome.Corrupt;

                patch(document);

                string json = document.ToJsonString(instance.TypeInfo.Options);

                if (!instance.TryValidatePatchedJson(filePath, json))
                    return JsonPatchOutcome.Corrupt;

                FileFingerprint beforeWrite = FileFingerprint.Capture(filePath);

                if (afterRead.DiffersFrom(beforeWrite))
                    return JsonPatchOutcome.Conflict;

                WriteJson(filePath, json);
                return JsonPatchOutcome.Applied;
            }
        }
        catch (Exception e)
        {
            Log.Warn($"Failed to patch JSON save '{filePath}': {e.Message}");
            return JsonPatchOutcome.Failed;
        }
    }

    /// <summary>
    ///     Whether the file or any of its rotating backups exists. Used to tell a character with no saved
    ///     profile from one whose main file is temporarily absent after an interrupted write.
    /// </summary>
    /// <param name="filePath">The main file path.</param>
    /// <returns><see langword="true"/> when a main file or backup is present.</returns>
    internal static bool HasSavedCopy(string filePath)
    {
        if (File.Exists(filePath))
            return true;

        for (int i = 1; i <= MAX_BACKUPS; i++)
        {
            if (File.Exists(GetBackupPath(filePath, i)))
                return true;
        }

        return false;
    }

    /// <summary>
    ///     Loads the newest readable backup for <paramref name="filePath"/> without writing or reporting
    ///     corruption, for callers that only need a fallback template.
    /// </summary>
    /// <param name="filePath">The main file path whose backups should be read.</param>
    /// <param name="result">The loaded instance, or null when no backup could be read.</param>
    /// <returns><c>true</c> when a backup produced an instance.</returns>
    internal static bool TryLoadFromBackups(string filePath, out T? result)
    {
        var instance = new T();

        using (CrossProcessLock fileLock = instance.AcquireLock(filePath))
        {
            if (!fileLock.Acquired)
            {
                result = null;
                return false;
            }

            for (int i = 1; i <= MAX_BACKUPS; i++)
            {
                instance.TryLoad(GetBackupPath(filePath, i), false, out result);

                if (result != null)
                {
                    result.ClearAutoSave();
                    return true;
                }
            }
        }

        result = null;
        return false;
    }

    /// <summary>Attempts to read and migrate the newest readable backup document for a missing main file.</summary>
    /// <param name="filePath">The main file path whose backups should be read.</param>
    /// <param name="pipeline">The save's migration pipeline, when it has one.</param>
    /// <param name="document">The recovered JSON document when successful.</param>
    /// <returns>Whether a backup was recovered, absent, or failed.</returns>
    private static BackupDocumentOutcome TryReadBackupDocument(
        string filePath,
        ConfigMigrationPipeline<JsonObject>? pipeline,
        out JsonObject? document
    )
    {
        document = null;
        bool sawBackup = false;
        BackupDocumentOutcome lastFailure = BackupDocumentOutcome.Corrupt;

        for (int i = 1; i <= MAX_BACKUPS; i++)
        {
            string backupPath = GetBackupPath(filePath, i);

            if (!File.Exists(backupPath))
                continue;

            sawBackup = true;
            string text;

            try
            {
                text = File.ReadAllText(backupPath);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                Log.Warn($"Failed to read JSON backup '{backupPath}': {e.Message}");
                lastFailure = BackupDocumentOutcome.Failed;
                continue;
            }

            DocumentStatus status = TryPrepareDocument(backupPath, text, pipeline, out JsonObject? parsed);

            if (status == DocumentStatus.Ready)
            {
                document = parsed;
                return BackupDocumentOutcome.Recovered;
            }

            if (status == DocumentStatus.AheadOfThisBuild)
                return BackupDocumentOutcome.AheadOfThisBuild;

            lastFailure = BackupDocumentOutcome.Corrupt;
        }

        return sawBackup ? lastFailure : BackupDocumentOutcome.None;
    }

    /// <summary>Migrates and parses one JSON document for patching without binding it to an instance.</summary>
    /// <param name="path">The file path, for logging only.</param>
    /// <param name="text">The raw JSON text.</param>
    /// <param name="pipeline">The save's migration pipeline, when it has one.</param>
    /// <param name="document">The parsed object when the status is ready.</param>
    /// <returns>Whether the text is ready to patch, corrupt, or ahead of this build.</returns>
    private static DocumentStatus TryPrepareDocument(
        string path,
        string text,
        ConfigMigrationPipeline<JsonObject>? pipeline,
        out JsonObject? document
    )
    {
        document = null;

        if (pipeline != null)
        {
            try
            {
                text = pipeline.Migrate(text).Text;
            }
            catch (ConfigVersionAheadException e)
            {
                Log.Warn($"Skipping JSON save '{path}': written by a newer build - {e.Message}");
                return DocumentStatus.AheadOfThisBuild;
            }
            catch (ConfigDocumentMalformedException e)
            {
                Log.Warn($"Skipping JSON save '{path}': malformed - {e.Message}");
                return DocumentStatus.Corrupt;
            }
            catch (ConfigMigrationException e)
            {
                Log.Warn($"Skipping JSON save '{path}': migration failed - {e.Message}");
                return DocumentStatus.Corrupt;
            }
        }

        try
        {
            if (JsonNode.Parse(text) is not JsonObject parsed)
                return DocumentStatus.Corrupt;

            document = parsed;
            return DocumentStatus.Ready;
        }
        catch (JsonException e)
        {
            Log.Warn($"Skipping JSON save '{path}': unreadable JSON - {e.Message}");
            return DocumentStatus.Corrupt;
        }
    }

    /// <summary>
    ///     Writes this instance to <paramref name="filePath"/>, first checking that the file has not
    ///     changed on disk since this instance loaded or last wrote it. On a change the write is
    ///     withheld and the user is asked which copy to keep - see
    ///     <see cref="JsonSaveConflictHandler"/>.
    /// </summary>
    /// <param name="filePath">The file to write.</param>
    /// <param name="lockTimeout">How long to wait for the cross-process mutex before skipping the write.</param>
    private bool SaveChecked(string filePath, TimeSpan lockTimeout)
    {
        ClearAutoSave();

        bool conflicted = false;
        DateTime diskModifiedUtc = default;

        using (CrossProcessLock fileLock = AcquireLock(filePath, lockTimeout))
        {
            if (!fileLock.Acquired)
            {
                Log.Warn($"Skipping save of '{filePath}': could not acquire cross-process lock.");
                QueueAutoSave();
                return false;
            }

            if (HasExternalChange(filePath, out FileFingerprint disk))
            {
                conflicted = true;
                diskModifiedUtc = disk.LastWriteUtc;
            }
            else
            {
                SaveCore(filePath);
                CaptureFingerprint(filePath);
            }
        }

        if (conflicted)
            RaiseConflict(filePath, diskModifiedUtc);

        return true;
    }

    /// <summary>
    ///     Announces a finished write to other clients through the shared lock file, for saves that opt
    ///     in via <see cref="ISharedSettingsSave" />.
    /// </summary>
    /// <param name="filePath">The file that was just written.</param>
    private void PublishSharedLock(string filePath)
    {
        if (this is ISharedSettingsSave)
            SharedSettingsLock.Notify(filePath);
    }

    /// <summary>
    ///     Remembers the current file identity so a later external change can be told apart from our
    ///     own writes. Called after every load and successful save.
    /// </summary>
    /// <param name="filePath">The file to fingerprint.</param>
    private void CaptureFingerprint(string filePath)
    {
        _fingerprintPath = filePath;
        _fingerprint = FileFingerprint.Capture(filePath);
    }

    /// <summary>
    ///     Whether the file changed since <see cref="CaptureFingerprint"/> last ran, judged by content
    ///     so a rewrite that leaves the bytes identical is not a conflict. False for a path this
    ///     instance never loaded, so a Save-As is never mistaken for a conflict.
    /// </summary>
    /// <param name="filePath">The file being saved to.</param>
    /// <param name="disk">The file's identity now, for the caller's conflict message.</param>
    private bool HasExternalChange(string filePath, out FileFingerprint disk)
    {
        disk = default;

        if (_fingerprint is not { } fingerprint || !string.Equals(filePath, _fingerprintPath, PathComparison))
            return false;

        disk = FileFingerprint.Capture(filePath);

        return fingerprint.DiffersFrom(disk);
    }

    /// <summary>
    ///     Withholds the write and asks the user which copy to keep. The on-disk version wins when
    ///     there is no prompt (headless, or before the UI is up).
    /// </summary>
    /// <param name="filePath">The conflicted file.</param>
    /// <param name="diskModifiedUtc">When the on-disk file was last written.</param>
    private void RaiseConflict(string filePath, DateTime diskModifiedUtc)
    {
        // The disk state the user is being asked about. The prompt can stay open a while, so a
        // change made meanwhile must be told apart from the one the question was raised over.
        FileFingerprint promptTimeDisk = FileFingerprint.Capture(filePath);
        IReadOnlyList<JsonValueChange> changes = DescribeChanges(filePath, out string? diskJson, out string? localJson);

        var conflict = new JsonSaveConflict(
            filePath,
            diskModifiedUtc,
            changes,
            diskJson,
            localJson,
            overwriteLocal =>
            {
                if (overwriteLocal)
                {
                    OverwritePromptedFile(filePath, promptTimeDisk);
                    return;
                }

                OnKeptDiskVersion();
            });

        if (!JsonSaveConflictHandler.Request(conflict))
        {
            Log.Warn($"JSON save '{filePath}' changed on disk since it was loaded; keeping the disk version.");
            OnKeptDiskVersion();
        }
    }

    /// <summary>
    ///     Lists what differs between the file on disk and this instance, for the conflict prompt,
    ///     and hands back both documents in the same shape for the full-diff report.
    ///     Best effort: an unreadable, unmigratable, or malformed disk file yields no list rather than
    ///     blocking the question, which is answerable without one.
    /// </summary>
    /// <param name="filePath">The conflicted file to compare against.</param>
    /// <param name="diskJson">The normalised on-disk document, or null when it could not be read.</param>
    /// <param name="localJson">The normalised in-memory document, or null when the comparison failed.</param>
    private IReadOnlyList<JsonValueChange> DescribeChanges(string filePath, out string? diskJson, out string? localJson)
    {
        diskJson = null;
        localJson = null;

        try
        {
            if (!File.Exists(filePath))
                return Array.Empty<JsonValueChange>();

            ConfigMigrationPipeline<JsonObject>? pipeline = MigrationPipeline;
            string localText = JsonSerializer.Serialize((T)this, TypeInfo);
            string diskText = File.ReadAllText(filePath);

            // Both sides are brought to the current shape and version first, so a migrated disk
            // file does not read as a pile of renamed fields.
            if (pipeline != null)
            {
                localText = pipeline.Stamp(localText);
                diskText = pipeline.Migrate(diskText).Text;
            }

            JsonNode? diskNode = JsonNode.Parse(diskText);
            JsonNode? localNode = JsonNode.Parse(localText);

            diskJson = diskText;
            localJson = localText;

            return JsonDiff.Compare(diskNode, localNode);
        }
        catch (Exception e)
        {
            Log.Warn($"Could not describe the changes in conflicted JSON save '{filePath}': {e.Message}");
            return Array.Empty<JsonValueChange>();
        }
    }

    /// <summary>
    ///     Writes this instance over the conflicted file after the user answered "keep this client's
    ///     version". Re-checks the file against the state the prompt was raised over: a change made
    ///     while the prompt was open was never shown to the user, so it is not clobbered - the
    ///     conflict is raised anew against the newer state instead.
    /// </summary>
    /// <param name="filePath">The conflicted file to write.</param>
    /// <param name="promptTimeDisk">The disk state at the moment the prompt was raised.</param>
    private void OverwritePromptedFile(string filePath, FileFingerprint promptTimeDisk)
    {
        bool conflicted = false;
        DateTime diskModifiedUtc = default;

        using (CrossProcessLock fileLock = AcquireLock(filePath))
        {
            if (!fileLock.Acquired)
            {
                Log.Warn($"Skipping overwrite of '{filePath}': could not acquire cross-process lock.");
                return;
            }

            FileFingerprint disk = FileFingerprint.Capture(filePath);

            if (disk.DiffersFrom(promptTimeDisk))
            {
                conflicted = true;
                diskModifiedUtc = disk.LastWriteUtc;
            }
            else
            {
                SaveCore(filePath);
                CaptureFingerprint(filePath);
            }
        }

        if (conflicted)
            RaiseConflict(filePath, diskModifiedUtc);
    }

    /// <summary>
    ///     Invoked when a save was withheld because the file on disk changed and the disk version was
    ///     kept - either by the user or because no prompt was available. Override to reload the disk
    ///     content into this instance so it stops diverging from the file.
    /// </summary>
    protected virtual void OnKeptDiskVersion() { }

    /// <summary>
    ///     Reads <paramref name="filePath" /> into a fresh instance, optionally binding the instance to
    ///     that path for its later saves.
    /// </summary>
    /// <param name="filePath">The main file to load.</param>
    /// <param name="pinSource">Whether the instance should remember where it came from.</param>
    /// <returns>The loaded instance, or a new one when nothing on disk could be used.</returns>
    private static T LoadInternal(string filePath, bool pinSource)
    {
        var instance = new T();
        T result;

        using (CrossProcessLock fileLock = instance.AcquireLock(filePath))
        {
            result = instance.LoadCore(filePath, fileLock.Acquired);

            // Captured while the lock is still held so a concurrent writer cannot slip in between the
            // load and the fingerprint read.
            result.CaptureFingerprint(filePath);
        }

        if (pinSource)
            result.SourcePath = filePath;

        // Binding sets every property through its setter, which would otherwise queue a save.
        result.ClearAutoSave();

        return result;
    }

    /// <summary>
    ///     Produces an instance from <paramref name="filePath" />, falling back through its backups and
    ///     finally to defaults - see <see cref="PersistFreshDefaults" /> for whether those are written.
    ///     Assumes the caller already holds the file lock for writes; when <paramref name="canWrite"/> is
    ///     false it reads without persisting migration or fresh defaults.
    /// </summary>
    /// <param name="filePath">The main file to load.</param>
    /// <param name="canWrite">Whether the caller obtained the file lock and may persist derived text.</param>
    /// <returns>The loaded instance, or a new one when nothing on disk could be used.</returns>
    private T LoadCore(string filePath, bool canWrite)
    {
        // Try the main file first. Only it gets the migrated text written back: a backup is read to
        // recover from, not to become the new main file.
        LoadOutcome outcome = TryLoad(filePath, canWrite, out T? loaded);

        if (loaded != null)
            return loaded;

        // The one outcome that says the file is intact rather than damaged, and so the one worth
        // more than anything that could replace it. A backup would be a staler copy of the same
        // settings that equally cannot be saved, so nothing is gained by reading one.
        if (outcome == LoadOutcome.AheadOfThisBuild)
            return NewLeavingFileIntact(filePath);

        // Copied now, before the fallbacks write over it, but reported only once the outcome is
        // known: what the user needs to hear differs between recovered settings and fresh defaults.
        bool hadMainFile = File.Exists(filePath);
        string? corruptCopy = hadMainFile && canWrite ? CorruptFileManager.Backup(filePath) : null;

        // Fall back through the rotating backups, newest first.
        for (int i = 1; i <= MAX_BACKUPS; i++)
        {
            TryLoad(GetBackupPath(filePath, i), false, out loaded);

            if (loaded == null)
                continue;

            Log.Warn($"Recovered JSON save '{filePath}' from backup {i}.");

            if (hadMainFile)
                CorruptFileManager.Report(filePath, corruptCopy, CorruptConfigFallback.Backup);

            return loaded;
        }

        // Nothing usable on disk - start fresh and persist it (already holding the lock).
        if (hadMainFile)
        {
            Log.Error($"Failed to load JSON save '{filePath}'; creating a fresh copy.");
            CorruptFileManager.Report(filePath, corruptCopy);
        }

        var fresh = new T();

        // A file that was there and failed is replaced regardless - leaving it re-reports every launch.
        if (canWrite && (hadMainFile || PersistFreshDefaults))
            fresh.SaveCore(filePath);

        return fresh;
    }

    /// <summary>
    ///     Answers a file written by a newer build with defaults that will never be written back over it.
    ///     <para>
    ///         Nothing is copied aside: the file is undamaged, and it is the only copy of settings the build
    ///         that wrote it still reads. Persisting defaults here would destroy them, and so would any save
    ///         later in the session - hence the suppression rather than a one-off skip.
    ///     </para>
    /// </summary>
    /// <param name="filePath">The file being left as it is.</param>
    /// <returns>A default instance whose saves are suppressed.</returns>
    private static T NewLeavingFileIntact(string filePath)
    {
        Log.Error($"JSON save '{filePath}' was written by a newer build; leaving it as it is and running on defaults.");
        CorruptFileManager.Report(filePath, null, CorruptConfigFallback.Preserved);

        var fresh = new T { _savesSuppressed = true };
        return fresh;
    }

    /// <summary>
    ///     Serializes and writes this instance, swallowing any failure. Assumes the caller already holds
    ///     the file lock. Announces the write once the file is on disk.
    /// </summary>
    /// <param name="filePath">The file to write.</param>
    private void SaveCore(string filePath)
    {
        if (_savesSuppressed)
        {
            Log.Trace($"Skipping save of '{filePath}': the file on disk is newer than this build can read.");
            return;
        }

        try
        {
            string json = JsonSerializer.Serialize((T)this, TypeInfo);
            ConfigMigrationPipeline<JsonObject>? pipeline = MigrationPipeline;

            // Stamped rather than serialized off a property, which could drift from the migration list.
            WriteJson(filePath, pipeline == null ? json : pipeline.Stamp(json));
            PublishSharedLock(filePath);
        }
        catch (Exception e)
        {
            // Mirrors the existing resolver behaviour: never let a save failure crash the client,
            // e.g. when multiple instances point at the same file.
            Log.Error($"Failed to save JSON '{filePath}': {e}");
        }
    }

    /// <summary>
    ///     Rotates the current file into the backups and publishes <paramref name="json" /> in its place.
    ///     <para>
    ///         The new content is staged first, so a write that fails - a full disk, a revoked permission -
    ///         leaves the file already on disk exactly as it was. The current version is copied into the
    ///         backups rather than moved, so the main file stays present until the atomic rename replaces it;
    ///         a crash or failure at any point leaves either the complete old file or the complete new one.
    ///     </para>
    /// </summary>
    /// <param name="filePath">The file to publish to. Its directory is created if missing.</param>
    /// <param name="json">The text to write.</param>
    /// <exception cref="IOException">The write, the rotation, or the publish failed.</exception>
    private static void WriteJson(string filePath, string json)
    {
        string stagedPath = AtomicFile.Stage(filePath, json);

        try
        {
            RotateBackups(filePath);
            AtomicFile.Publish(stagedPath, filePath);
        }
        catch
        {
            AtomicFile.Delete(stagedPath);
            throw;
        }
    }

    /// <summary>
    ///     Reads one candidate file, migrating its shape where <see cref="MigrationPipeline" /> says to.
    /// </summary>
    /// <param name="path">The file to read.</param>
    /// <param name="persistMigration">
    ///     Whether a migration that changed the text should be written back
    ///     to <paramref name="path" />. False when reading a backup, which stays as it was found.
    /// </param>
    /// <param name="result">The instance, when one was produced.</param>
    /// <returns>What became of the attempt.</returns>
    private LoadOutcome TryLoad(string path, bool persistMigration, out T? result)
    {
        result = null;

        if (!File.Exists(path))
            return LoadOutcome.Unreadable;

        string jsonText;

        try
        {
            jsonText = File.ReadAllText(path);
        }
        catch (Exception e)
        {
            Log.Warn($"Failed to read JSON save '{path}': {e.Message}");
            return LoadOutcome.Unreadable;
        }

        ConfigMigrationPipeline<JsonObject>? pipeline = MigrationPipeline;
        bool shapeChanged = false;

        if (pipeline != null)
        {
            ConfigMigrationResult migration;

            try
            {
                migration = pipeline.Migrate(jsonText);
            }
            catch (ConfigDocumentMalformedException e)
            {
                // Not a document at all, so nothing was established about its shape - a backup of the
                // same file may well still be readable.
                Log.Warn($"Failed to parse JSON save '{path}': {e.Message}");
                return LoadOutcome.Unreadable;
            }
            catch (ConfigVersionAheadException e)
            {
                Log.Error($"JSON save '{path}' was written by a newer build - {e.Message}");
                return LoadOutcome.AheadOfThisBuild;
            }
            catch (ConfigMigrationException e)
            {
                // The document parsed and its version was one this build starts from, so a migration
                // failing over it points at the content, not at the build. Damaged like any other
                // unreadable file, and answered the same way.
                Log.Error($"Cannot migrate JSON save '{path}' to the current shape - {e}");
                return LoadOutcome.Unreadable;
            }

            jsonText = migration.Text;
            shapeChanged = migration.Changed;
        }

        if (!TryBind(path, jsonText, out result))
            return LoadOutcome.Unreadable;

        // Written back only now, with the bind standing as proof the migrated text is usable.
        if (shapeChanged && persistMigration)
            TryPersistFile(path, jsonText);

        return LoadOutcome.Loaded;
    }

    /// <summary>
    ///     Validates that patched text still binds to the save type's serialized members before it
    ///     replaces the target file, without constructing <typeparamref name="T"/> (whose setters may have
    ///     side effects). Unknown fields stay ignored as they are during a normal load.
    /// </summary>
    /// <param name="path">The file path, for logging only.</param>
    /// <param name="json">The complete patched document text.</param>
    /// <returns><c>true</c> when every known property value fits its metadata type.</returns>
    private bool TryValidatePatchedJson(string path, string json)
    {
        JsonObject? document;

        try
        {
            document = JsonNode.Parse(json) as JsonObject;
        }
        catch (JsonException)
        {
            return false;
        }

        if (document == null)
            return false;

        JsonSerializerOptions baseOptions = TypeInfo.Options;

        foreach (KeyValuePair<string, JsonNode?> entry in document)
        {
            JsonPropertyInfo? property = FindSerializedProperty(entry.Key);

            if (property == null)
                continue;

            string valueJson = entry.Value?.ToJsonString(baseOptions) ?? "null";
            JsonSerializerOptions options = baseOptions;

            if (property.CustomConverter is { } converter)
            {
                options = new JsonSerializerOptions(baseOptions);
                options.Converters.Add(converter);
            }

            try
            {
                JsonSerializer.Deserialize(valueJson, property.PropertyType, options);
            }
            catch (Exception e) when (e is JsonException or NotSupportedException)
            {
                Log.Warn(
                    $"Skipping JSON save '{path}': patched property '{entry.Key}' does not bind - {e.Message}"
                );
                return false;
            }
        }

        return true;
    }

    /// <summary>Finds the serialized property metadata matching a JSON property name.</summary>
    /// <param name="jsonName">The property name as it appears in the JSON document.</param>
    /// <returns>The property metadata, or null for an unknown or ignored field.</returns>
    private JsonPropertyInfo? FindSerializedProperty(string jsonName)
    {
        foreach (JsonPropertyInfo property in TypeInfo.Properties)
        {
            if (!string.Equals(property.Name, jsonName, StringComparison.Ordinal))
                continue;

            if (property.IsExtensionData || (property.Get == null && property.Set == null))
                return null;

            return property;
        }

        return null;
    }

    /// <summary>Deserializes prepared text, reporting failure rather than raising it.</summary>
    /// <param name="path">The file the text came from, for logging only.</param>
    /// <param name="json">Text already brought to the current shape.</param>
    /// <param name="result">The bound instance, or null when the text did not bind.</param>
    /// <returns><c>true</c> when an instance was produced, <c>false</c> otherwise.</returns>
    private bool TryBind(string path, string json, out T? result)
    {
        result = null;

        try
        {
            result = JsonSerializer.Deserialize(json, TypeInfo);
            return result != null;
        }
        catch (Exception e)
        {
            Log.Warn($"Failed to load JSON save '{path}': {e.Message}");
            return false;
        }
    }

    /// <summary>
    ///     Writes migrated text back over the file it came from, rotating the pre-migration version into
    ///     the backups. Logged rather than raised on failure: the caller's instance is already good, and
    ///     the next load simply migrates again.
    /// </summary>
    /// <param name="filePath">The file the migrated text came from.</param>
    /// <param name="content">The migrated text, already shown to bind.</param>
    private static void TryPersistFile(string filePath, string content)
    {
        try
        {
            WriteJson(filePath, content);
        }
        catch (Exception e)
        {
            Log.Error($"Failed to write migrated JSON save '{filePath}': {e}");
        }
    }

    /// <summary>
    ///     Shifts the rotating backups up one slot, dropping the oldest, then copies the current file into
    ///     slot 1. The main file itself is left in place until the caller publishes its replacement.
    /// </summary>
    /// <param name="filePath">The main file being rotated out.</param>
    /// <exception cref="IOException">A slot could not be deleted, copied, or moved.</exception>
    private static void RotateBackups(string filePath)
    {
        if (!File.Exists(filePath))
            return;

        string firstBackup = GetBackupPath(filePath, 1);

        // A retry after a failed publish sees the main file already copied into slot 1; shifting
        // again would fill the backup slots with identical copies and drop older recovery points.
        if (File.Exists(firstBackup) && SameFileContent(filePath, firstBackup))
            return;

        string backupDir = GetBackupDirectory(filePath);
        Directory.CreateDirectory(backupDir);

        // Shifted up one by overwriting moves (4 -> 5, then 3 -> 4, ...). The oldest slot is replaced
        // rather than emptied first, so a move that fails has not already discarded a version.
        for (int i = MAX_BACKUPS - 1; i > 0; i--)
        {
            string current = GetBackupPath(filePath, i);

            if (File.Exists(current))
                File.Move(current, GetBackupPath(filePath, i + 1), overwrite: true);
        }

        File.Copy(filePath, firstBackup, overwrite: true);
    }

    /// <summary>Whether two files hold identical bytes, used to avoid rotating an unchanged main copy.</summary>
    /// <param name="left">One file path.</param>
    /// <param name="right">The other file path.</param>
    /// <returns><see langword="true"/> when both exist and compare equal; false on any difference or read failure.</returns>
    private static bool SameFileContent(string left, string right)
    {
        try
        {
            var leftInfo = new FileInfo(left);
            var rightInfo = new FileInfo(right);

            if (leftInfo.Length != rightInfo.Length)
                return false;

            using FileStream leftStream = File.OpenRead(left);
            using FileStream rightStream = File.OpenRead(right);
            Span<byte> leftBuffer = stackalloc byte[4096];
            Span<byte> rightBuffer = stackalloc byte[4096];

            while (true)
            {
                int leftRead = leftStream.Read(leftBuffer);
                int rightRead = rightStream.Read(rightBuffer);

                if (leftRead != rightRead)
                    return false;

                if (leftRead == 0)
                    return true;

                if (!leftBuffer[..leftRead].SequenceEqual(rightBuffer[..rightRead]))
                    return false;
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private static string GetBackupDirectory(string filePath) => Path.Combine(Path.GetDirectoryName(filePath) ?? string.Empty, Constants.BACKUP_FOLDER);

    private static string GetBackupPath(string filePath, int index) => Path.Combine(GetBackupDirectory(filePath), $"{Path.GetFileName(filePath)}.{index}");

    /// <summary>
    ///     Updates the given property with the given value if it is different from the current one.
    ///     Raises the <see cref="PropertyChanged" /> event, if a change has occurred
    /// </summary>
    /// <param name="storage">The field to update</param>
    /// <param name="value">The value to set</param>
    /// <param name="propertyName">The name of the property being updated</param>
    /// <typeparam name="TFieldType">The type of property being updated</typeparam>
    /// <returns><c>true</c> if a change has occurred, <c>false</c> otherwise</returns>
    protected bool SetProperty<TFieldType>(ref TFieldType storage, TFieldType value, [CallerMemberName] string? propertyName = null)
    {
        if (EqualityComparer<TFieldType>.Default.Equals(storage, value))
            return false;

        storage = value;
        OnPropertyChanged(propertyName);
        return true;
    }

    /// <summary>
    ///     Raises the <see cref="PropertyChanged" /> event with the specified property name
    /// </summary>
    /// <param name="propertyName">The property that was updated. Passed by the compiler.</param>
    protected void OnPropertyChanged([CallerMemberName] string? propertyName = null)
    {
        QueueAutoSave();
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }

    /// <summary>
    ///     Raises <see cref="PropertyChanged" /> and queues an auto-save for an in-place mutation that
    ///     cannot go through a property setter, such as adding to a stored collection.
    /// </summary>
    /// <param name="propertyName">The property holding the mutated value. Passed by the compiler.</param>
    internal void NotifyChanged([CallerMemberName] string? propertyName = null) => OnPropertyChanged(propertyName);

    /// <summary>
    ///     Writes this save when the debounce timer has marked it due. Call from the main game loop so the
    ///     write stays on the thread that owns the settings.
    /// </summary>
    internal void UpdateAutoSave()
    {
        lock (_autoSaveGate)
        {
            if (!_autoSaveDue)
                return;

            _autoSaveDue = false;
        }

        // Auto-save executes on the game loop. A competing client holding the mutex must not stall
        // rendering for the full save timeout; a failed non-blocking attempt re-arms the debounce.
        SaveChecked(SourcePath ?? FilePath, TimeSpan.Zero);
    }

    /// <summary>Queues a debounced auto-save after a property changed.</summary>
    private void QueueAutoSave()
    {
        int delay = AutoSaveDebounceMs;
        if (delay <= 0)
            return;

        Debounce debounce;

        lock (_autoSaveGate)
            debounce = _autoSave ??= new Debounce(MarkAutoSaveDue, delay);

        debounce.Invoke();
    }

    /// <summary>Timer callback: marks the save due for the next <see cref="UpdateAutoSave" />.</summary>
    private void MarkAutoSaveDue()
    {
        lock (_autoSaveGate)
            _autoSaveDue = true;
    }

    /// <summary>Cancels a pending auto-save, if any.</summary>
    private void ClearAutoSave()
    {
        Debounce? debounce;

        lock (_autoSaveGate)
        {
            _autoSaveDue = false;
            debounce = _autoSave;
        }

        debounce?.Cancel();
    }

    /// <summary>
    ///     Stops and releases the auto-save timer. Call when this instance is being replaced or dropped.
    /// </summary>
    internal void StopAutoSave()
    {
        Debounce? debounce;

        lock (_autoSaveGate)
        {
            _autoSaveDue = false;
            debounce = _autoSave;
            _autoSave = null;
        }

        debounce?.Dispose();
    }

    /// <summary>
    ///     Acquires a cross-process lock guarding this file. A save can be touched by multiple client
    ///     instances at once regardless of scope - Global files share the <c>Data</c> folder, but Server/
    ///     Account/Char files can also collide when the same server/account/character is logged in from more
    ///     than one client - so every scope is protected with a named mutex keyed on the file path.
    /// </summary>
    private CrossProcessLock AcquireLock(string? filePath = null, TimeSpan? timeout = null) =>
        new CrossProcessLock(filePath ?? FilePath, timeout ?? CrossProcessLock.DefaultTimeout);

    /// <summary>
    ///     A file's content at one moment, used to detect that another process created, deleted or
    ///     changed the file since this instance last touched it. Judged by SHA-256 rather than
    ///     timestamps so a rewrite that leaves the bytes identical is not mistaken for a change.
    /// </summary>
    private readonly record struct FileFingerprint(bool Exists, byte[]? Sha256, DateTime LastWriteUtc)
    {
        /// <summary>Reads the current identity of <paramref name="filePath"/>, missing file included.</summary>
        public static FileFingerprint Capture(string filePath)
        {
            var info = new FileInfo(filePath);

            if (!info.Exists)
                return new FileFingerprint(false, null, default);

            try
            {
                using var stream = File.OpenRead(filePath);
                return new FileFingerprint(true, SHA256.HashData(stream), info.LastWriteTimeUtc);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // The read raced a delete, an exclusive lock, or a revoked permission. Report it as
                // missing so the caller treats an uncertain state as changed rather than as unchanged.
                return new FileFingerprint(false, null, default);
            }
        }

        /// <summary>Whether <paramref name="other"/> describes a different file state.</summary>
        public bool DiffersFrom(FileFingerprint other) =>
            Exists != other.Exists || !Equals(Sha256, other.Sha256);

        private static bool Equals(byte[]? left, byte[]? right) =>
            left == null ? right == null : right != null && left.AsSpan().SequenceEqual(right);
    }

    /// <summary>
    ///     Why one candidate file did not yield an instance, which decides whether another is worth trying.
    /// </summary>
    private enum LoadOutcome
    {
        /// <summary>An instance was produced.</summary>
        Loaded,

        /// <summary>
        ///     Missing text, unreadable text, text that defeated a migration, or text that did not bind.
        ///     Damaged either way, so another copy may still be good and this one may be replaced.
        /// </summary>
        Unreadable,

        /// <summary>
        ///     Intact, but at a version above the highest this build knows. Not damaged and not to be
        ///     replaced - see <see cref="NewLeavingFileIntact" />.
        /// </summary>
        AheadOfThisBuild
    }

    /// <summary>Outcome of a single-property patch to an unloaded save file.</summary>
    internal enum JsonPatchOutcome
    {
        /// <summary>The property was written.</summary>
        Applied,

        /// <summary>The file does not exist.</summary>
        Missing,

        /// <summary>The file was unreadable, malformed, or failed its migration.</summary>
        Corrupt,

        /// <summary>The file was written by a newer build and was left untouched.</summary>
        AheadOfThisBuild,

        /// <summary>The file changed while the patch was being prepared and was left untouched.</summary>
        Conflict,

        /// <summary>An IO or other failure prevented the write; the file was left untouched.</summary>
        Failed
    }

    /// <summary>Whether a JSON document could be prepared for patching.</summary>
    private enum DocumentStatus
    {
        /// <summary>The document parsed and is ready to patch.</summary>
        Ready,

        /// <summary>The document was unreadable, malformed, or failed its migration.</summary>
        Corrupt,

        /// <summary>The document was written by a newer build.</summary>
        AheadOfThisBuild
    }

    /// <summary>Outcome of trying to recover a missing main document from its backups.</summary>
    private enum BackupDocumentOutcome
    {
        /// <summary>A backup parsed and is ready to patch.</summary>
        Recovered,

        /// <summary>No backup file exists.</summary>
        None,

        /// <summary>A backup exists but could not be read or parsed.</summary>
        Corrupt,

        /// <summary>A backup was written by a newer build.</summary>
        AheadOfThisBuild,

        /// <summary>A backup exists but could not be read from disk.</summary>
        Failed
    }

    private sealed class CrossProcessLock : IDisposable
    {
        /// <summary>Default wait for explicit saves, which may retry until the competing write finishes.</summary>
        public static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(10);

        private readonly Mutex _mutex;
        private readonly bool _acquired;

        /// <summary>Whether this instance owns the mutex. False when acquisition timed out.</summary>
        public bool Acquired => _acquired;

        public CrossProcessLock(string key, TimeSpan timeout)
        {
            _mutex = new Mutex(false, BuildMutexName(key));

            try
            {
                _acquired = _mutex.WaitOne(timeout);

                if (!_acquired)
                    Log.Warn($"Timed out acquiring cross-process lock for '{key}'; skipping the write.");
            }
            catch (AbandonedMutexException)
            {
                // A previous owner crashed without releasing; we now own the mutex.
                _acquired = true;
            }
        }

        public void Dispose()
        {
            if (_acquired)
                try { _mutex.ReleaseMutex(); }
                catch
                {
                    /* best effort */
                }

            _mutex.Dispose();
        }

        private static string BuildMutexName(string key)
        {
            // Named mutexes can't contain path separators, so hash the path into a stable, valid name.
            string hash = Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes(key)));

            // The Global\ prefix makes the mutex machine-wide on Windows; it isn't used on Unix.
            string prefix = CUOEnviroment.IsUnix ? string.Empty : "Global\\";

            return $"{prefix}TazUO_JsonSave_{hash}";
        }
    }
}
