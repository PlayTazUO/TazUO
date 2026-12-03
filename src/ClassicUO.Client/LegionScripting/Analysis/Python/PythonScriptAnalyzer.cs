#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using ClassicUO.Utility.Logging;
using IronPython.Compiler;
using IronPython.Compiler.Ast;
using IronPython.Hosting;
using IronPython.Runtime;
using Microsoft.Scripting;
using Microsoft.Scripting.Hosting;
using Microsoft.Scripting.Hosting.Providers;
using Microsoft.Scripting.Runtime;

namespace ClassicUO.LegionScripting.Analysis.Python;

/// <summary>
/// Analyses a Python script through the IronPython AST, with a second tokenizer pass for comments.
/// </summary>
/// <remarks>
/// Syntax only - no module is imported and no code runs, so this is safe on a script that was never
/// started. Parse errors are swallowed: a script being edited is broken most of the time, and the
/// parser still yields a usable tree for the parts it understood.
/// <para>
/// Python has no <c>const</c>, so the UPPER_SNAKE naming convention is the only available signal.
/// </para>
/// </remarks>
public sealed class PythonScriptAnalyzer : ScriptAnalyzer
{
    /// <summary>
    /// Engine used only to obtain a parser and a tokenizer. Shared because creating one is costly,
    /// and kept apart from the per-script engines so analysing cannot touch a running script's state.
    /// </summary>
    private static readonly Lazy<ScriptEngine> ParseEngine = new(() => global::IronPython.Hosting.Python.CreateEngine());

    private PythonAst? _ast;
    private PythonCommentIndex? _comments;

    /// <inheritdoc />
    public PythonScriptAnalyzer(string[]? lines) : base(lines)
    {
    }

    private PythonAst? Ast => _ast ??= ParseModule(Source, ErrorSink.Null);

    private PythonCommentIndex Comments => _comments ??= PythonCommentIndex.Build(ParseEngine.Value, Source, Lines);

    /// <inheritdoc />
    public override ScriptConstantSymbol[] GetConstants(ScriptConstantScopes scopes)
    {
        try
        {
            ScriptReductionContext context = ReductionContext;
            var symbols = new List<ScriptConstantSymbol>();

            foreach (PythonConstantMeta meta in GetConstantMeta(scopes))
            {
                ScriptConstantSymbol? symbol = meta.Reduce(context);

                if (symbol is not null)
                    symbols.Add(symbol);
            }

            return symbols.ToArray();
        }
        catch (Exception ex)
        {
            Log.Error($"Failed to analyse Python constants: {ex}");

            return [];
        }
    }

    /// <inheritdoc />
    public override ScriptValueProblem ValidateValue(ScriptConstantSymbol constant, string editedText)
    {
        string rendered = constant.Value.Render(editedText);
        var errors = new CountingErrorSink();
        PythonAst? tree = ParseModule($"_ = {rendered}", errors);

        if (tree is null || errors.Count > 0)
            return ScriptValueProblem.Syntax;

        if (constant.ValidationKind is not { } declared)
            return ScriptValueProblem.None;

        var replacement = new AssignedValueFinder();
        tree.Walk(replacement);

        if (replacement.Value is null)
            return ScriptValueProblem.Syntax;

        return IsAssignable(declared, PythonConstantMeta.KindOf(replacement.Value))
            ? ScriptValueProblem.None
            : ScriptValueProblem.Type;
    }

    /// <summary>
    /// Every constant assignment in the requested scopes, in source order, with its full syntactic
    /// detail intact.
    /// </summary>
    /// <param name="scopes">Which declaration scopes to descend into.</param>
    /// <returns>The assignments found; empty if the module could not be parsed.</returns>
    internal PythonConstantMeta[] GetConstantMeta(ScriptConstantScopes scopes)
    {
        PythonAst? ast = Ast;

        if (ast is null)
            return [];

        var collector = new ConstantCollector(Source, Comments, scopes);
        ast.Walk(collector);

        return collector.Declarations.ToArray();
    }

    /// <summary>Parses source into a module AST.</summary>
    /// <param name="source">Full module source.</param>
    /// <param name="errors">Where parse errors go. Discarded for whole-script analysis, counted when validating.</param>
    /// <returns>The AST, or null if the parser could not produce one.</returns>
    private static PythonAst? ParseModule(string source, ErrorSink errors)
    {
        ScriptEngine engine = ParseEngine.Value;
        SourceUnit unit = HostingHelpers.GetSourceUnit(engine.CreateScriptSourceFromString(source, SourceCodeKind.File));
        LanguageContext language = HostingHelpers.GetLanguageContext(engine);
        var context = new CompilerContext(unit, language.GetCompilerOptions(), errors);

        using Parser parser = Parser.CreateParser(context, (PythonOptions)language.Options);

        return parser.ParseFile(false);
    }

    /// <summary>
    /// Walks a module collecting constant assignments, tracking the enclosing class and function
    /// chain as it goes.
    /// </summary>
    private sealed class ConstantCollector : PythonWalker
    {
        public List<PythonConstantMeta> Declarations { get; } = [];

        private readonly string _source;
        private readonly PythonCommentIndex _comments;
        private readonly ScriptConstantScopes _scopes;
        private readonly Stack<ScriptScope> _scope = new();
        private readonly Dictionary<Statement, string> _docstrings = [];

        public ConstantCollector(string source, PythonCommentIndex comments, ScriptConstantScopes scopes)
        {
            _source = source;
            _comments = comments;
            _scopes = scopes;
        }

        /// <summary>
        /// Pairs each statement with the string literal that follows it, which is how Python attaches
        /// documentation to an attribute. Siblings are only visible here, not from the assignment.
        /// </summary>
        public override bool Walk(SuiteStatement node)
        {
            IList<Statement> statements = node.Statements;

            for (int i = 0; i < statements.Count - 1; i++)
            {
                if (statements[i] is not (AssignmentStatement or AnnotatedAssignStatement))
                    continue;

                if (statements[i + 1] is ExpressionStatement { Expression: ConstantExpression { Value: string docstring } })
                    _docstrings[statements[i]] = docstring.Trim();
            }

            return true;
        }

        /// <summary>Enters a class scope so its constants carry it as their path.</summary>
        /// <returns>False when neither class members nor anything nested inside them was asked for.</returns>
        public override bool Walk(ClassDefinition node)
        {
            _scope.Push(new ScriptScope(node.Name, ScriptScopeKind.Type));

            // A function lives inside a class, so class bodies still have to be entered to reach one.
            return _scopes.HasFlag(ScriptConstantScopes.Type) || _scopes.HasFlag(ScriptConstantScopes.Callable);
        }

        /// <inheritdoc />
        public override void PostWalk(ClassDefinition node) => _scope.Pop();

        /// <summary>Enters a function scope. Its assignments are locals, so descending is opt-in.</summary>
        public override bool Walk(FunctionDefinition node)
        {
            bool isMethod = _scope.Count > 0 && _scope.Peek().Kind == ScriptScopeKind.Type;
            _scope.Push(new ScriptScope(node.Name, isMethod ? ScriptScopeKind.Method : ScriptScopeKind.Function));

            return _scopes.HasFlag(ScriptConstantScopes.Callable);
        }

        /// <inheritdoc />
        public override void PostWalk(FunctionDefinition node) => _scope.Pop();

        /// <summary>Takes <c>NAME = value</c>. Chained and tuple targets are not single constants.</summary>
        public override bool Walk(AssignmentStatement node)
        {
            if (node.Left.Count == 1 && node.Left[0] is NameExpression target)
                TryAdd(node, target, node.Right, annotation: null);

            return false;
        }

        /// <summary>Takes the annotated form, <c>NAME: int = value</c>.</summary>
        public override bool Walk(AnnotatedAssignStatement node)
        {
            if (node is { Target: NameExpression target, Value: not null })
                TryAdd(node, target, node.Value, node.Annotation);

            return false;
        }

        /// <summary>Records an assignment whose name reads as a constant and whose scope was requested.</summary>
        private void TryAdd(Statement statement, NameExpression target, Expression value, Expression? annotation)
        {
            if (!ScriptNamingConvention.IsConstantName(target.Name) || (_scopes & CurrentScope()) == 0)
                return;

            int line = value.Start.Line - 1;

            Declarations.Add(new PythonConstantMeta
            {
                Name = target.Name,
                SymbolKind = ScriptSymbolKind.Constant,
                Scope = _scope.Reverse().ToArray(),
                Range = statement.ToScriptRange(),
                NameRange = target.ToScriptRange(),
                Value = value,
                Source = _source,
                Annotation = annotation is null ? null : SourceOf(annotation),
                LeadingComments = _comments.BlockAbove(line),
                TrailingComment = _comments.TrailingOn(line),
                Docstring = _docstrings.GetValueOrDefault(statement),
            });
        }

        /// <summary>Which single scope the walker is currently inside.</summary>
        private ScriptConstantScopes CurrentScope() => _scope.Count == 0
            ? ScriptConstantScopes.TopLevel
            : _scope.Peek().Kind switch
            {
                ScriptScopeKind.Method or ScriptScopeKind.Function => ScriptConstantScopes.Callable,
                _ => ScriptConstantScopes.Type,
            };

        private string? SourceOf(Expression expression)
        {
            if (expression.StartIndex < 0 || expression.EndIndex > _source.Length || expression.EndIndex <= expression.StartIndex)
                return null;

            return _source.Substring(expression.StartIndex, expression.EndIndex - expression.StartIndex);
        }
    }

    /// <summary>Counts parse errors instead of discarding them, so a validation can tell them apart.</summary>
    private sealed class CountingErrorSink : ErrorSink
    {
        public int Count { get; private set; }

        public override void Add(SourceUnit source, string message, SourceSpan span, int errorCode, Severity severity)
        {
            if (severity is Severity.Error or Severity.FatalError)
                Count++;
        }
    }

    /// <summary>Picks the assigned expression out of a one-statement probe module.</summary>
    private sealed class AssignedValueFinder : PythonWalker
    {
        public Expression? Value { get; private set; }

        public override bool Walk(AssignmentStatement node)
        {
            Value ??= node.Right;

            return false;
        }
    }
}
