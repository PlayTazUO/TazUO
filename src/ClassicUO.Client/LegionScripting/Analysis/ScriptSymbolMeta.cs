#nullable enable

namespace ClassicUO.LegionScripting.Analysis;

/// <summary>Common ground for a symbol as its parser sees it: identity, scope, and position</summary>
/// <remarks>
///     The semantic half of the analysis layer, internal to it - consumers get the reduced form instead,
///     see <see cref="IReducible{TSymbol}" />. Subclasses add the language detail and the raw AST node.
/// </remarks>
public abstract class ScriptSymbolMeta
{
    /// <summary>Declared identifier, without any enclosing scope</summary>
    public required string Name { get; init; }

    /// <summary>Enclosing construct chain, outermost first; empty for a top-level declaration</summary>
    public required ScriptScope[] Scope { get; init; }

    /// <summary>Region the whole declaration occupies</summary>
    public required ScriptRange Range { get; init; }
}
