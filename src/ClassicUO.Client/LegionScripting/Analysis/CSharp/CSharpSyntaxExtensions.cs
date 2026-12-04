#nullable enable
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;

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

    /// <summary>The zero-based range an arbitrary span occupies in a tree's source.</summary>
    /// <param name="tree">Tree the span indexes.</param>
    /// <param name="span">Span to locate.</param>
    /// <returns>The span's range in the raw source.</returns>
    public static ScriptRange ToScriptRange(this SyntaxTree tree, TextSpan span)
    {
        FileLinePositionSpan located = tree.GetLineSpan(span);

        return new ScriptRange(
            new ScriptPosition(located.StartLinePosition.Line, located.StartLinePosition.Character),
            new ScriptPosition(located.EndLinePosition.Line, located.EndLinePosition.Character)
        );
    }

    /// <summary>The zero-based range strictly between two tokens, exclusive of both.</summary>
    /// <param name="open">Token on the left.</param>
    /// <param name="close">Token on the right.</param>
    /// <returns>The region between them.</returns>
    public static ScriptRange RangeBetween(SyntaxToken open, SyntaxToken close) =>
        open.SyntaxTree!.ToScriptRange(TextSpan.FromBounds(open.Span.End, close.Span.Start));
}
