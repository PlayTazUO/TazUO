#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using ClassicUO.Utility.Logging;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace ClassicUO.LegionScripting.Analysis.CSharp;

/// <summary>
/// Analyses a C# script through the Roslyn syntax tree. Parsed in
/// <see cref="SourceCodeKind.Script" /> mode to match how the script is actually compiled, so
/// top-level declarations are legal.
/// </summary>
/// <remarks>
/// Syntax only - no compilation, no semantic model, no references. A half-edited script still yields
/// a usable tree for the parts the parser understood, and nothing here can execute user code.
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
            var symbols = new List<ScriptConstantSymbol>();

            foreach (CSharpConstantMeta meta in GetConstantMeta(scopes))
            {
                ScriptConstantSymbol? symbol = meta.Reduce(context);

                if (symbol is not null)
                    symbols.Add(symbol);
            }

            return symbols.ToArray();
        }
        catch (Exception ex)
        {
            Log.Error($"Failed to analyse C# constants: {ex}");

            return [];
        }
    }

    /// <inheritdoc />
    public override ScriptValueProblem ValidateValue(ScriptConstantSymbol constant, string editedText)
    {
        string rendered = constant.Value.Render(editedText);

        // Wrapped in an assignment so trailing junk is a parse error rather than silently ignored,
        // which is what a bare expression parse would do.
        SyntaxTree tree = CSharpSyntaxTree.ParseText(
            $"_ = {rendered};",
            new CSharpParseOptions(kind: SourceCodeKind.Script)
        );

        if (tree.GetDiagnostics().Any(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error))
            return ScriptValueProblem.Syntax;

        if (constant.ValidationKind is not { } declared)
            return ScriptValueProblem.None;

        ExpressionSyntax? replacement = tree.GetRoot()
            .DescendantNodes()
            .OfType<AssignmentExpressionSyntax>()
            .FirstOrDefault()
            ?.Right;

        if (replacement is null)
            return ScriptValueProblem.Syntax;

        return IsAssignable(declared, CSharpConstantMeta.KindOf(replacement))
            ? ScriptValueProblem.None
            : ScriptValueProblem.Type;
    }

    /// <summary>
    /// Every constant declaration in the requested scopes, in source order, with its full syntactic
    /// detail intact.
    /// </summary>
    /// <param name="scopes">Which declaration scopes to descend into.</param>
    /// <returns>The declarations found.</returns>
    internal CSharpConstantMeta[] GetConstantMeta(ScriptConstantScopes scopes)
    {
        var declarations = new List<CSharpConstantMeta>();

        foreach (SyntaxNode node in Tree.GetRoot().DescendantNodes(child => DescendInto(child, scopes)))
        {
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
        }

        return declarations.ToArray();
    }

    /// <summary>
    /// Whether a node's children can hold a declaration the request asked for. Pruning here is what
    /// makes an excluded scope free rather than merely hidden.
    /// </summary>
    private static bool DescendInto(SyntaxNode node, ScriptConstantScopes scopes) => node switch
    {
        BlockSyntax => scopes.HasFlag(ScriptConstantScopes.Callable),

        // A method lives inside a type, so type bodies still have to be entered to reach one.
        BaseTypeDeclarationSyntax => scopes.HasFlag(ScriptConstantScopes.Type)
                                     || scopes.HasFlag(ScriptConstantScopes.Callable),

        _ => true,
    };

    /// <summary>
    /// Records one declaration's initialized declarators. <c>const</c> admits any name - the keyword
    /// is the language declaring immutability. Everything else has to look like a constant, which is
    /// how arrays, illegal as <c>const</c>, get included.
    /// </summary>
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
        ScriptRange declarationRange = owner.ToScriptRange();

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
                SymbolKind = ScriptSymbolKind.Constant,
                Scope = scope,
                Range = declarationRange,
                NameRange = declarator.Identifier.ToScriptRange(),
                Initializer = declarator.Initializer.Value,
                DeclaredType = declaration.Type.ToString(),
                IsConst = isConst,
                IsStatic = modifiers.Any(SyntaxKind.StaticKeyword),
                IsReadOnly = modifiers.Any(SyntaxKind.ReadOnlyKeyword),
                DocComment = docComment,
                LeadingComments = leadingComments,
                TrailingComment = trailingComment,
            });
        }
    }

    /// <summary>Which single scope a declaration sits in, decided by its innermost relevant ancestor.</summary>
    private static ScriptConstantScopes ScopeOf(SyntaxNode declaration)
    {
        foreach (SyntaxNode ancestor in declaration.Ancestors())
        {
            switch (ancestor)
            {
                case BaseMethodDeclarationSyntax or LocalFunctionStatementSyntax or AccessorDeclarationSyntax
                    or AnonymousFunctionExpressionSyntax:
                    return ScriptConstantScopes.Callable;

                case BaseTypeDeclarationSyntax:
                    return ScriptConstantScopes.Type;
            }
        }

        return ScriptConstantScopes.TopLevel;
    }

    /// <summary>The enclosing construct chain, outermost first. Dotted namespaces become one segment each.</summary>
    private static ScriptScope[] ScopePath(SyntaxNode node)
    {
        var segments = new List<ScriptScope>();

        foreach (SyntaxNode ancestor in node.Ancestors())
        {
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

                // Reversed going in, so the single reverse below leaves "A.B" as A, B.
                case BaseNamespaceDeclarationSyntax ns:
                    segments.AddRange(ns.Name.ToString()
                        .Split('.')
                        .Reverse()
                        .Select(part => new ScriptScope(part, ScriptScopeKind.Namespace)));
                    break;
            }
        }

        if (segments.Count == 0)
            return [];

        segments.Reverse();

        return segments.ToArray();
    }
}
