#nullable enable

namespace ClassicUO.LegionScripting.Analysis;

/// <summary>
/// The shape of a constant's initializer, as the syntax alone reveals it. Drives which editor a
/// value gets and whether an edit can be checked against anything.
/// </summary>
public enum ScriptValueKind
{
    /// <summary>
    /// Not a literal - an expression, a call, a reference to another symbol. Resolving it would need
    /// a semantic model, so neither its type nor a user's replacement can be checked.
    /// </summary>
    Unknown,

    /// <summary>An integer literal, decimal or hexadecimal.</summary>
    Integer,

    /// <summary>A real-number literal.</summary>
    Float,

    /// <summary>A boolean literal. Carries no casing - that comes from the language on write.</summary>
    Boolean,

    /// <summary>A string literal, of any quoting style the language allows.</summary>
    String,

    /// <summary>A list, tuple, array or collection literal whose elements are individually addressable.</summary>
    Collection,
}
