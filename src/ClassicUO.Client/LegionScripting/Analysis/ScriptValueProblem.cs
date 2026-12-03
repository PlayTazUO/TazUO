#nullable enable

namespace ClassicUO.LegionScripting.Analysis;

/// <summary>What is wrong with a value a user typed, if anything.</summary>
public enum ScriptValueProblem
{
    /// <summary>Nothing the analyzer can check is wrong with it.</summary>
    None,

    /// <summary>The language cannot parse it - bad escaping, an unterminated string, stray punctuation.</summary>
    Syntax,

    /// <summary>It parses, but not as the type the declaration states.</summary>
    Type,
}
