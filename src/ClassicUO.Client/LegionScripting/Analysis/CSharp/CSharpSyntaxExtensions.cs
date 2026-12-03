#nullable enable
using Microsoft.CodeAnalysis;

namespace ClassicUO.LegionScripting.Analysis.CSharp;

/// <summary>Bridges Roslyn's position model onto the analysis layer's.</summary>
internal static class CSharpSyntaxExtensions
{
    /// <summary>The zero-based range a node occupies, resolved against the tree it came out of.</summary>
    /// <param name="node">Node to locate.</param>
    /// <returns>The node's range in the raw source.</returns>
    public static ScriptRange ToScriptRange(this SyntaxNode node)
    {
        FileLinePositionSpan span = node.SyntaxTree.GetLineSpan(node.Span);

        return new ScriptRange(
            new ScriptPosition(span.StartLinePosition.Line, span.StartLinePosition.Character),
            new ScriptPosition(span.EndLinePosition.Line, span.EndLinePosition.Character)
        );
    }

    /// <summary>The zero-based range a token occupies, resolved against the tree it came out of.</summary>
    /// <param name="token">Token to locate.</param>
    /// <returns>The token's range in the raw source.</returns>
    public static ScriptRange ToScriptRange(this SyntaxToken token)
    {
        FileLinePositionSpan span = token.SyntaxTree!.GetLineSpan(token.Span);

        return new ScriptRange(
            new ScriptPosition(span.StartLinePosition.Line, span.StartLinePosition.Character),
            new ScriptPosition(span.EndLinePosition.Line, span.EndLinePosition.Character)
        );
    }
}
