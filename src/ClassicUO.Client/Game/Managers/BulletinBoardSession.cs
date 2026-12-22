#nullable enable

using System.Collections.Generic;

namespace ClassicUO.Game.Managers;

/// <summary>
/// Board title and summary entries shared by the classic gump and the modern window so switching
/// views keeps the loaded list. Not thread-safe; UI thread only.
/// </summary>
public sealed class BulletinBoardSession
{
    #region Types

    public enum MessageKind : byte
    {
        Compose = 0,
        Incoming = 1,
        Own = 2
    }

    public sealed class Entry
    {
        public uint Serial { get; }
        public string Poster { get; }
        public string Subject { get; }
        public string DateTime { get; }
        public string Summary { get; }

        public Entry(uint serial, string poster, string subject, string dateTime, string? summary = null)
        {
            Serial = serial;
            Poster = poster;
            Subject = subject;
            DateTime = dateTime;
            Summary = summary ?? $"{poster} - {subject} - {dateTime}";
        }
    }

    public sealed class Message
    {
        public uint MessageSerial { get; init; }
        public string Poster { get; init; } = string.Empty;
        public string Subject { get; init; } = string.Empty;
        public string DateTime { get; init; } = string.Empty;
        public string Body { get; init; } = string.Empty;
        public MessageKind Kind { get; init; }
    }

    #endregion

    #region Private Members

    private readonly List<Entry> _entries = new();

    #endregion

    #region Accessors

    public uint Serial { get; }
    public string Name { get; }
    public IReadOnlyList<Entry> Entries => _entries;

    #endregion

    #region Ctor

    public BulletinBoardSession(uint serial, string name)
    {
        Serial = serial;
        Name = name;
    }

    #endregion

    #region Public Methods

    /// <summary>Replaces any entry with the same message serial and appends the new one.</summary>
    public void AddEntry(uint serial, string poster, string subject, string dateTime)
    {
        _entries.RemoveAll(e => e.Serial == serial);
        _entries.Add(new Entry(serial, poster, subject, dateTime));
    }

    /// <summary>Adds an entry whose summary is already formatted.</summary>
    public void AddRawEntry(uint serial, string summary)
    {
        _entries.RemoveAll(e => e.Serial == serial);
        _entries.Add(new Entry(serial, summary, string.Empty, string.Empty, summary));
    }

    /// <summary>Removes the entry with the given message serial.</summary>
    /// <returns>True when an entry was removed.</returns>
    public bool RemoveEntry(uint serial) => _entries.RemoveAll(e => e.Serial == serial) > 0;

    #endregion
}
