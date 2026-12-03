#nullable enable
using IronPython.Compiler.Ast;

namespace ClassicUO.LegionScripting.Analysis.Python;

/// <summary>Bridges IronPython's position model onto the analysis layer's.</summary>
internal static class PythonAstExtensions
{
    /// <summary>The zero-based range a node occupies.</summary>
    /// <param name="node">Node to locate.</param>
    /// <returns>The node's range in the raw source.</returns>
    /// <remarks>IronPython reports lines and columns 1-based on both axes.</remarks>
    public static ScriptRange ToScriptRange(this Node node) => new(
        new ScriptPosition(node.Start.Line - 1, node.Start.Column - 1),
        new ScriptPosition(node.End.Line - 1, node.End.Column - 1)
    );
}
