namespace ClassicUO.Configuration
{
    /// <summary>
    /// The persistence bucket a setting belongs to, matching the folder layout in
    /// <see cref="JsonSaveLocationHelper"/>.
    /// </summary>
    public enum SettingsScope
    {
        /// <summary>The current character's profile folder.</summary>
        Char,

        /// <summary>The current server and account folder.</summary>
        Account,

        /// <summary>The current server folder.</summary>
        Server,

        /// <summary>The shared <c>Data</c> folder.</summary>
        Global
    }
}
