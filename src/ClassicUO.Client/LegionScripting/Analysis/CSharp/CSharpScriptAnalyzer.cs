#nullable enable

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using ClassicUO.Utility.Logging;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace ClassicUO.LegionScripting.Analysis.CSharp;

/// <summary>
///     Analyzes a C# script through the Roslyn syntax tree, parsed in
///     <see cref="SourceCodeKind.Script" /> mode to match how it is actually compiled.
/// </summary>
/// <remarks>
///     Syntax only - no compilation, no semantic model, no references - so nothing here can execute user
///     code, and a half-edited script still yields a usable tree.
/// </remarks>
public sealed class CSharpScriptAnalyzer : ScriptAnalyzer
{
    private SyntaxTree? _tree;

    /// <inheritdoc />
    public CSharpScriptAnalyzer(string[]? lines) : base(lines)
    {
    }

    private SyntaxTree Tree => _tree ??= CSharpSyntaxTree.ParseText(
        Source,
        new CSharpParseOptions(kind: SourceCodeKind.Script)
    );

    /// <inheritdoc />
    public override ScriptConstantSymbol[] GetConstants(ScriptConstantScopes scopes)
    {
        try
        {
            ScriptReductionContext context = ReductionContext;
            return GetConstantMeta(scopes).Select(meta => meta.Reduce(context)).OfType<ScriptConstantSymbol>().ToArray();
        }
        catch (Exception ex)
        {
            Log.Error($"Failed to analyze C# constants: {ex}");

            return [];
        }
    }

    /// <inheritdoc />
    public override ScriptValueProblem ValidateValue(ScriptConstantSymbol constant, string editedText)
    {
        // Per keystroke on arbitrary text - a throwing parser reports a problem, not escapes to the UI.
        try
        {
            string rendered = constant.Value.Render(editedText);

            // Wrapped in an assignment, so a value that is not an expression fails to parse rather than
            // being silently accepted the way a bare expression parse would.
            SyntaxTree tree = CSharpSyntaxTree.ParseText(
                $"_ = {rendered};",
                new CSharpParseOptions(kind: SourceCodeKind.Script)
            );

            if (tree.GetDiagnostics().Any(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error))
                return ScriptValueProblem.Syntax;

            // Parsing cleanly is not enough: `5; DoThing()` is two legal statements, and writing it would
            // graft the second into the declaration.
            if (!IsSoleAssignment(tree.GetRoot(), out ExpressionSyntax? replacement))
                return ScriptValueProblem.Syntax;

            // An implicitly typed array needs an element to infer from; `new[] {  }` is CS0826, which a
            // syntax-only parse accepts.
            if (replacement is ImplicitArrayCreationExpressionSyntax { Initializer.Expressions.Count: 0 } || !ArrayBoundMatchesElements(replacement))
                return ScriptValueProblem.Syntax;

            if (constant.ValidationKind is not { } declared)
                return ScriptValueProblem.None;

            return IsAssignable(declared, CSharpConstantMeta.KindOf(replacement))
                ? ScriptValueProblem.None
                : ScriptValueProblem.Type;
        }
        catch (Exception ex)
        {
            Log.Error($"Failed to validate C# constant '{constant.Name}': {ex}");
            return ScriptValueProblem.Syntax;
        }
    }

    /// <summary>Whether an array written with an explicit length still has that many elements</summary>
    /// <param name="replacement">The replacement expression</param>
    /// <returns>False only when the two provably disagree</returns>
    /// <remarks>
    ///     <c>new int[2] { 1 }</c> is CS0847, which a syntax-only parse accepts. A length that is not a
    ///     plain literal cannot be compared, so it is left alone rather than guessed at.
    /// </remarks>
    private static bool ArrayBoundMatchesElements(ExpressionSyntax replacement)
    {
        if (replacement is not ArrayCreationExpressionSyntax { Initializer: not null } array)
            return true;

        ExpressionSyntax[] sizes = array.Type.RankSpecifiers.Count == 0
            ? []
            : array.Type.RankSpecifiers[0].Sizes.ToArray();

        if (sizes is not [LiteralExpressionSyntax { Token.Value: int declared }])
            return true;

        return declared == array.Initializer.Expressions.Count;
    }

    /// <summary>Whether a validation probe parsed as nothing but the assignment it was wrapped in</summary>
    /// <param name="root">Root of the probe's tree</param>
    /// <param name="replacement">The assigned expression, or null when the shape does not match</param>
    /// <returns>False when the probe holds anything besides that one assignment</returns>
    /// <remarks>
    ///     The semicolon has to still be there: a script's final expression may omit it, so a value ending
    ///     in <c>// x</c> comments the terminator away and still parses - the declaration's would go too.
    /// </remarks>
    private static bool IsSoleAssignment(SyntaxNode root, [NotNullWhen(true)] out ExpressionSyntax? replacement)
    {
        replacement = null;
        SyntaxNode[] statements = root.ChildNodes().ToArray();

        if (statements is not
            [
                GlobalStatementSyntax
                {
                    Statement: ExpressionStatementSyntax
                    {
                        SemicolonToken.IsMissing: false,
                        Expression: AssignmentExpressionSyntax assignment
                    }
                }
            ])
            return false;

        replacement = assignment.Right;

        return true;
    }

    /// <summary>Every constant declaration in the requested scopes, with its syntactic detail intact</summary>
    /// <param name="scopes">Which declaration scopes to descend into</param>
    /// <returns>The declarations found, in source order</returns>
    internal CSharpConstantMeta[] GetConstantMeta(ScriptConstantScopes scopes)
    {
        var declarations = new List<CSharpConstantMeta>();

        foreach (SyntaxNode node in Tree.GetRoot().DescendantNodes(child => DescendInto(child, scopes)))
            // In script mode a top-level declaration is a field of the implicit script class, so both
            // arms are reachable: fields cover top level and type members, locals cover method bodies.
            switch (node)
            {
                case FieldDeclarationSyntax field:
                    Collect(declarations, field, field.Declaration, field.Modifiers, scopes);
                    break;

                case LocalDeclarationStatementSyntax local:
                    Collect(declarations, local, local.Declaration, local.Modifiers, scopes);
                    break;
            }

        return declarations.ToArray();
    }

    /// <summary>Whether a node's children can hold a declaration the request asked for</summary>
    /// <param name="node">Node whose children are in question</param>
    /// <param name="scopes">Scopes the request asked for</param>
    /// <returns>True to walk into it</returns>
    /// <remarks>Pruning here is what makes an excluded scope free rather than merely hidden</remarks>
    private static bool DescendInto(SyntaxNode node, ScriptConstantScopes scopes) => node switch
    {
        BlockSyntax => scopes.HasFlag(ScriptConstantScopes.Callable),

        // A method lives inside a type, so type bodies still have to be entered to reach one.
        BaseTypeDeclarationSyntax => scopes.HasFlag(ScriptConstantScopes.Type)
                                     || scopes.HasFlag(ScriptConstantScopes.Callable),

        _ => true
    };

    /// <summary>Records one declaration's initialized declarators</summary>
    /// <param name="output">List to add to</param>
    /// <param name="owner">The declaration node, which owns the comments and the range</param>
    /// <param name="declaration">Its variable declaration</param>
    /// <param name="modifiers">Its modifiers</param>
    /// <param name="scopes">Scopes the request asked for</param>
    /// <remarks>
    ///     <c>const</c> admits any name - the keyword is the language declaring immutability. Everything
    ///     else must look like a constant, which is how arrays, illegal as <c>const</c>, get included.
    /// </remarks>
    private static void Collect(
        List<CSharpConstantMeta> output,
        SyntaxNode owner,
        VariableDeclarationSyntax declaration,
        SyntaxTokenList modifiers,
        ScriptConstantScopes scopes
    )
    {
        if ((scopes & ScopeOf(owner)) == 0)
            return;

        bool isConst = modifiers.Any(SyntaxKind.ConstKeyword);
        string[] leadingComments = CSharpTriviaReader.ReadLeadingComments(owner, out string? docComment);
        string? trailingComment = CSharpTriviaReader.ReadTrailingComment(owner);
        ScriptScope[] scope = ScopePath(owner);
        var declarationRange = owner.ToScriptRange();

        foreach (VariableDeclaratorSyntax declarator in declaration.Variables)
        {
            if (declarator.Initializer is null)
                continue;

            string name = declarator.Identifier.ValueText;

            if (!isConst && !ScriptNamingConvention.IsConstantName(name))
                continue;

            output.Add(new CSharpConstantMeta
            {
                Name = name,
                Scope = scope,
                Range = declarationRange,
                NameRange = declarator.Identifier.ToScriptRange(),
                Initializer = declarator.Initializer.Value,
                DeclaredType = declaration.Type.ToString(),
                DocComment = docComment,
                LeadingComments = leadingComments,
                TrailingComment = trailingComment
            });
        }
    }

    /// <summary>Which single scope a declaration sits in, decided by its innermost relevant ancestor</summary>
    /// <param name="declaration">Declaration to place</param>
    /// <returns>The scope it belongs to</returns>
    private static ScriptConstantScopes ScopeOf(SyntaxNode declaration)
    {
        foreach (SyntaxNode ancestor in declaration.Ancestors())
            switch (ancestor)
            {
                case BaseMethodDeclarationSyntax or LocalFunctionStatementSyntax or AccessorDeclarationSyntax
                    or AnonymousFunctionExpressionSyntax:
                    return ScriptConstantScopes.Callable;

                case BaseTypeDeclarationSyntax:
                    return ScriptConstantScopes.Type;
            }

        return ScriptConstantScopes.TopLevel;
    }

    /// <summary>The enclosing construct chain, outermost first; a dotted namespace becomes one segment per part</summary>
    /// <param name="node">Node to trace</param>
    /// <returns>The chain, or empty at top level</returns>
    private static ScriptScope[] ScopePath(SyntaxNode node)
    {
        var segments = new List<ScriptScope>();

        foreach (SyntaxNode ancestor in node.Ancestors())
            switch (ancestor)
            {
                case BaseTypeDeclarationSyntax type:
                    segments.Add(new ScriptScope(type.Identifier.ValueText, ScriptScopeKind.Type));
                    break;

                case MethodDeclarationSyntax method:
                    segments.Add(new ScriptScope(method.Identifier.ValueText, ScriptScopeKind.Method));
                    break;

                case ConstructorDeclarationSyntax constructor:
                    segments.Add(new ScriptScope(constructor.Identifier.ValueText, ScriptScopeKind.Method));
                    break;

                case PropertyDeclarationSyntax property:
                    segments.Add(new ScriptScope(property.Identifier.ValueText, ScriptScopeKind.Method));
                    break;

                case LocalFunctionStatementSyntax localFunction:
                    segments.Add(new ScriptScope(localFunction.Identifier.ValueText, ScriptScopeKind.Function));
                    break;

                // Reversed going in, so the single reverse below leaves "A.B" as A, B
                case BaseNamespaceDeclarationSyntax ns:
                    segments.AddRange(ns.Name.ToString()
                        .Split('.')
                        .Reverse()
                        .Select(part => new ScriptScope(part, ScriptScopeKind.Namespace)));
                    break;
            }

        if (segments.Count == 0)
            return [];

        segments.Reverse();

        return segments.ToArray();
    }
}
