#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using ClassicUO.Utility.Logging;
using IronPython.Compiler;
using IronPython.Compiler.Ast;
using IronPython.Runtime;
using Microsoft.Scripting;
using Microsoft.Scripting.Hosting;
using Microsoft.Scripting.Hosting.Providers;
using Microsoft.Scripting.Runtime;

namespace ClassicUO.LegionScripting.Analysis.Python;

/// <summary>Analyzes a Python script through the IronPython AST, with a second tokenizer pass for comments</summary>
/// <remarks>
///     Syntax only - no module is imported and no code runs. Parse errors are swallowed: a script being
///     edited is broken most of the time, and the parser still yields a usable tree for what it understood.
///     <para>Python has no <c>const</c>, so UPPER_SNAKE naming is the only available signal.</para>
/// </remarks>
public sealed class PythonScriptAnalyzer : ScriptAnalyzer
{
    /// <summary>
    ///     Engine used only to obtain a parser and a tokenizer. Shared because creating one is costly,
    ///     and kept apart from the per-script engines so analysing cannot touch a running script's state.
    /// </summary>
    private static readonly Lazy<ScriptEngine> _parseEngine = new(IronPython.Hosting.Python.CreateEngine);

    private PythonAst? _ast;
    private PythonCommentIndex? _comments;

    /// <inheritdoc />
    public PythonScriptAnalyzer(string[]? lines) : base(lines)
    {
    }

    private PythonAst? Ast => _ast ??= ParseModule(Source, ErrorSink.Null);

    private PythonCommentIndex Comments => _comments ??= PythonCommentIndex.Build(_parseEngine.Value, Source, Lines);

    /// <inheritdoc />
    public override ScriptConstantSymbol[] GetConstants(ScriptConstantScopes scopes)
    {
        try
        {
            ScriptReductionContext context = ReductionContext;
            return GetConstantMeta(scopes)
                .Select(meta => meta.Reduce(context))
                .OfType<ScriptConstantSymbol>()
                .ToArray();
        }
        catch (Exception ex)
        {
            Log.Error($"Failed to analyze Python constants: {ex}");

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

            // The probe would end at the comment, hiding that the same comment, spliced back into the
            // script, swallows the declaration's line from that point on.
            if (PythonCommentIndex.ContainsComment(_parseEngine.Value, rendered))
                return ScriptValueProblem.Syntax;

            var errors = new CountingErrorSink();
            PythonAst? tree = ParseModule($"_ = {rendered}", errors);

            if (tree is null || errors.Count > 0)
                return ScriptValueProblem.Syntax;

            // Parsing cleanly is not enough: `5; print(1)` is two legal statements on one line, and writing
            // it would graft the second into the declaration.
            if (SoleAssignedValue(tree) is not { } replacement)
                return ScriptValueProblem.Syntax;

            if (constant.ValidationKind is not { } declared)
                return ScriptValueProblem.None;

            return IsAssignable(declared, PythonConstantMeta.KindOf(replacement))
                ? ScriptValueProblem.None
                : ScriptValueProblem.Type;
        }
        catch (Exception ex)
        {
            Log.Error($"Failed to validate Python constant '{constant.Name}': {ex}");
            return ScriptValueProblem.Syntax;
        }
    }

    /// <summary>Every constant assignment in the requested scopes, with its syntactic detail intact</summary>
    /// <param name="scopes">Which declaration scopes to descend into</param>
    /// <returns>The assignments found in source order; empty if the module could not be parsed</returns>
    internal PythonConstantMeta[] GetConstantMeta(ScriptConstantScopes scopes)
    {
        PythonAst? ast = Ast;

        if (ast is null)
            return [];

        var collector = new ConstantCollector(Source, Comments, scopes);
        ast.Walk(collector);

        return collector.Collected();
    }

    /// <summary>Parses source into a module AST</summary>
    /// <param name="source">Full module source</param>
    /// <param name="errors">Where parse errors go: discarded for whole-script analysis, counted when validating</param>
    /// <returns>The AST, or null if the parser could not produce one</returns>
    private static PythonAst? ParseModule(string source, ErrorSink errors)
    {
        ScriptEngine engine = _parseEngine.Value;
        SourceUnit unit = HostingHelpers.GetSourceUnit(engine.CreateScriptSourceFromString(source, SourceCodeKind.File));
        LanguageContext language = HostingHelpers.GetLanguageContext(engine);
        var context = new CompilerContext(unit, language.GetCompilerOptions(), errors);

        using var parser = Parser.CreateParser(context, (PythonOptions)language.Options);
        return parser.ParseFile(false);
    }

    /// <summary>The assigned expression of a validation probe, if that is all the probe holds</summary>
    /// <param name="tree">The parsed probe module</param>
    /// <returns>The assigned expression, or null when the module holds anything else</returns>
    private static Expression? SoleAssignedValue(PythonAst tree)
    {
        Statement body = tree.Body;

        // A module body is a suite; anything past the first statement came from the edited value.
        if (body is SuiteStatement suite)
        {
            if (suite.Statements.Count != 1)
                return null;

            body = suite.Statements[0];
        }

        return body is AssignmentStatement { Left.Count: 1 } assignment ? assignment.Right : null;
    }

    /// <summary>Walks a module collecting constant assignments, tracking the enclosing scope chain</summary>
    /// <remarks>
    ///     Everything is collected first and judged afterwards, which is what makes
    ///     <c>global</c>/<c>nonlocal</c> fall out for free: those may sit after the assignment they
    ///     govern, or inside a conditional, so no mid-walk decision could account for them.
    /// </remarks>
    private sealed class ConstantCollector : PythonWalker
    {
        private readonly List<PythonConstantMeta> _candidates = [];
        private readonly PythonCommentIndex _comments;
        private readonly Dictionary<Statement, string> _docstrings = [];

        /// <summary>
        ///     Names a scope declared as belonging to an outer scope, keyed by the scope that said so.
        ///     Assignments to these write someone else's variable rather than declaring one.
        /// </summary>
        private readonly HashSet<(string Scope, string Name)> _namesOwnedByOuterScope = [];

        private readonly Stack<ScriptScope> _scope = new();
        private readonly ScriptConstantScopes _scopes;

        private readonly string _source;

        public ConstantCollector(string source, PythonCommentIndex comments, ScriptConstantScopes scopes)
        {
            _source = source;
            _comments = comments;
            _scopes = scopes;
        }

        /// <summary>Pairs each statement with the string literal after it, Python's attribute docstring</summary>
        /// <param name="node">Suite being walked</param>
        /// <returns>True, to keep walking into it</returns>
        /// <remarks>Done here because the sibling is not reachable from the assignment itself</remarks>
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

        /// <summary>The constants found, less any assignment that only writes an outer scope's variable</summary>
        /// <returns>The surviving declarations, in source order</returns>
        /// <remarks>Call once the walk has finished</remarks>
        public PythonConstantMeta[] Collected() => _candidates
            .Where(candidate => !_namesOwnedByOuterScope.Contains((PathOf(candidate.Scope), candidate.Name)))
            .ToArray();

        /// <summary>Enters a class scope so its constants carry it as their path</summary>
        /// <param name="node">Class being entered</param>
        /// <returns>False when neither class members nor anything nested inside them was asked for</returns>
        public override bool Walk(ClassDefinition node)
        {
            _scope.Push(new ScriptScope(node.Name, ScriptScopeKind.Type));

            // A function lives inside a class, so class bodies still have to be entered to reach one.
            return _scopes.HasFlag(ScriptConstantScopes.Type) || _scopes.HasFlag(ScriptConstantScopes.Callable);
        }

        /// <inheritdoc />
        public override void PostWalk(ClassDefinition node) => _scope.Pop();

        /// <summary>Enters a function scope; its assignments are locals, so descending is opt-in</summary>
        /// <param name="node">Function being entered</param>
        /// <returns>True only when callable scope was asked for</returns>
        public override bool Walk(FunctionDefinition node)
        {
            bool isMethod = _scope.Count > 0 && _scope.Peek().Kind == ScriptScopeKind.Type;
            _scope.Push(new ScriptScope(node.Name, isMethod ? ScriptScopeKind.Method : ScriptScopeKind.Function));

            return _scopes.HasFlag(ScriptConstantScopes.Callable);
        }

        /// <inheritdoc />
        public override void PostWalk(FunctionDefinition node) => _scope.Pop();

        /// <summary>Notes a <c>global</c> declaration, which hands the named variables to module scope</summary>
        /// <param name="node">Statement being read</param>
        /// <returns>False - it has no children worth walking</returns>
        public override bool Walk(GlobalStatement node)
        {
            NoteNamesOwnedByOuterScope(node.Names);
            return false;
        }

        /// <summary>Notes a <c>nonlocal</c> declaration, which hands the named variables to an enclosing function</summary>
        /// <param name="node">Statement being read</param>
        /// <returns>False - it has no children worth walking</returns>
        /// <remarks>Such a variable is written from an inner scope by design, so it is never a constant</remarks>
        public override bool Walk(NonlocalStatement node)
        {
            NoteNamesOwnedByOuterScope(node.Names);
            return false;
        }

        /// <summary>Records that the current scope does not own the given names</summary>
        /// <param name="names">Names the declaration covers; one statement may list several</param>
        /// <remarks>
        ///     Applies in a class body as much as in a function - <c>global FOO</c> there makes
        ///     <c>FOO = 5</c> write the module global rather than declare a class attribute. Module scope
        ///     is exempt, where the statement is a silent no-op and recording it would suppress the very
        ///     <c>FOO = 5</c> beneath it.
        /// </remarks>
        private void NoteNamesOwnedByOuterScope(IList<string> names)
        {
            if (_scope.Count == 0)
                return;

            string scope = PathOf(_scope.Reverse().ToArray());

            foreach (string name in names)
                _namesOwnedByOuterScope.Add((scope, name));
        }

        /// <summary>Takes <c>NAME = value</c>; chained and tuple targets are not single constants</summary>
        /// <param name="node">Assignment being read</param>
        /// <returns>False - the value is recorded whole, so its children do not need walking</returns>
        public override bool Walk(AssignmentStatement node)
        {
            if (node.Left.Count == 1 && node.Left[0] is NameExpression target)
                TryAdd(node, target, node.Right, null);

            return false;
        }

        /// <summary>Takes the annotated form, <c>NAME: int = value</c></summary>
        /// <param name="node">Assignment being read</param>
        /// <returns>False - the value is recorded whole, so its children do not need walking</returns>
        public override bool Walk(AnnotatedAssignStatement node)
        {
            if (node is { Target: NameExpression target, Value: not null })
                TryAdd(node, target, node.Value, node.Annotation);

            return false;
        }

        /// <summary>Records an assignment whose name reads as a constant and whose scope was requested</summary>
        /// <param name="statement">The whole statement, which owns the range and the docstring</param>
        /// <param name="target">The assigned name</param>
        /// <param name="value">The assigned expression</param>
        /// <param name="annotation">Its annotation, or null for a plain assignment</param>
        private void TryAdd(Statement statement, NameExpression target, Expression value, Expression? annotation)
        {
            if (!ScriptNamingConvention.IsConstantName(target.Name) || (_scopes & CurrentScope()) == 0)
                return;

            int line = value.Start.Line - 1;

            _candidates.Add(new PythonConstantMeta
            {
                Name = target.Name,
                Scope = _scope.Reverse().ToArray(),
                Range = statement.ToScriptRange(),
                NameRange = target.ToScriptRange(),
                Value = value,
                Source = _source,
                Annotation = annotation is null ? null : SourceOf(annotation),
                LeadingComments = _comments.BlockAbove(line),
                TrailingComment = _comments.TrailingOn(line),
                Docstring = _docstrings.GetValueOrDefault(statement)
            });
        }

        /// <summary>The dotted scope path used to key a name against the scope that declared it</summary>
        /// <param name="scope">Scope chain, outermost first</param>
        /// <returns>The dotted path; empty for module scope</returns>
        private static string PathOf(ScriptScope[] scope) => string.Join('.', scope.Select(segment => segment.Name));

        /// <summary>Which single scope the walker is currently inside</summary>
        /// <returns>The scope flag matching the innermost entry</returns>
        private ScriptConstantScopes CurrentScope() => _scope.Count == 0
            ? ScriptConstantScopes.TopLevel
            : _scope.Peek().Kind switch
            {
                ScriptScopeKind.Method or ScriptScopeKind.Function => ScriptConstantScopes.Callable,
                _ => ScriptConstantScopes.Type
            };

        /// <summary>An expression's verbatim source text</summary>
        /// <param name="expression">Expression to read</param>
        /// <returns>Its source, or null when its indices do not fit the module</returns>
        private string? SourceOf(Expression expression)
        {
            if (expression.StartIndex < 0 || expression.EndIndex > _source.Length || expression.EndIndex <= expression.StartIndex)
                return null;

            return _source.Substring(expression.StartIndex, expression.EndIndex - expression.StartIndex);
        }
    }

    /// <summary>Counts parse errors instead of discarding them, so a validation can tell them apart</summary>
    private sealed class CountingErrorSink : ErrorSink
    {
        public int Count { get; private set; }

        /// <inheritdoc />
        public override void Add(SourceUnit source, string message, SourceSpan span, int errorCode, Severity severity)
        {
            if (severity is Severity.Error or Severity.FatalError)
                Count++;
        }
    }
}
