#nullable enable

namespace ClassicUO.LegionScripting.Analysis;

/// <summary>
///     Common ground for a symbol as its parser sees it: identity, where it lives, and where it sits in
///     the file. Subclasses add the language-specific detail and the raw AST node.
/// </summary>
/// <remarks>
///     This is the semantic half of the analysis layer and is internal to it. Consumers get the reduced
///     form instead - see <see cref="IReducible{TSymbol}" />.
/// </remarks>
public abstract class ScriptSymbolMeta
{
    /// <summary>Declared identifier, without any enclosing scope.</summary>
    public required string Name { get; init; }

    /// <summary>What this symbol represents.</summary>
    public required ScriptSymbolKind SymbolKind { get; init; }

    /// <summary>Enclosing construct chain, outermost first. Empty for a top-level declaration.</summary>
    public required ScriptScope[] Scope { get; init; }

    /// <summary>Region the whole declaration occupies.</summary>
    public required ScriptRange Range { get; init; }
}
