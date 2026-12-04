#nullable enable

namespace ClassicUO.LegionScripting.Analysis;

/// <summary>
///     What a reduction needs from outside the symbol being reduced.
/// </summary>
/// <param name="Lines">
///     The script's raw lines. A reduction validates its recorded span against these: the parser and
///     the line array are separate views of the same file, and that check is the only thing tying them
///     together.
/// </param>
public readonly record struct ScriptReductionContext(string[] Lines);

/// <summary>
///     A semantic node that can shed its syntax tree and become a plain symbol. Implementors hold a raw
///     AST node; the reduced form holds none, so it is safe to keep, cache or hand to UI after the tree
///     is gone.
/// </summary>
/// <typeparam name="TSymbol">The reduced form this node produces.</typeparam>
public interface IReducible<out TSymbol>
{
    /// <summary>Reduces this node to its symbolic form.</summary>
    /// <param name="context">Everything the reduction needs that the node does not carry.</param>
    /// <returns>The symbol, or null when the node cannot be reduced safely.</returns>
    TSymbol? Reduce(in ScriptReductionContext context);
}
