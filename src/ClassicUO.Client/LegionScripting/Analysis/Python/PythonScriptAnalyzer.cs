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

/// <summary>
///     Analyzes a Python script through the IronPython AST, with a second tokenizer pass for comments.
/// </summary>
/// <remarks>
///     Syntax only - no module is imported and no code runs, so this is safe on a script that was never
///     started. Parse errors are swallowed: a script being edited is broken most of the time, and the
///     parser still yields a usable tree for the parts it understood.
///     <para>
///         Python has no <c>const</c>, so the UPPER_SNAKE naming convention is the only available signal.
///     </para>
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

        // Parsing cleanly is not enough: `5; print(1)` is two perfectly legal statements on one line,
        // and writing it would graft the second one into the declaration. Demand that the probe came
        // back as the single assignment it was built to be.
        if (SoleAssignedValue(tree) is not { } replacement)
            return ScriptValueProblem.Syntax;

        if (constant.ValidationKind is not { } declared)
            return ScriptValueProblem.None;

        return IsAssignable(declared, PythonConstantMeta.KindOf(replacement))
            ? ScriptValueProblem.None
            : ScriptValueProblem.Type;
    }

    /// <summary>
    ///     Every constant assignment in the requested scopes, in source order, with its full syntactic
    ///     detail intact.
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

        return collector.Collected();
    }

    /// <summary>Parses source into a module AST.</summary>
    /// <param name="source">Full module source.</param>
    /// <param name="errors">Where parse errors go. Discarded for whole-script analysis, counted when validating.</param>
    /// <returns>The AST, or null if the parser could not produce one.</returns>
    private static PythonAst? ParseModule(string source, ErrorSink errors)
    {
        ScriptEngine engine = _parseEngine.Value;
        SourceUnit unit = HostingHelpers.GetSourceUnit(engine.CreateScriptSourceFromString(source, SourceCodeKind.File));
        LanguageContext language = HostingHelpers.GetLanguageContext(engine);
        var context = new CompilerContext(unit, language.GetCompilerOptions(), errors);

        using var parser = Parser.CreateParser(context, (PythonOptions)language.Options);
        return parser.ParseFile(false);
    }

    /// <summary>
    ///     Walks a module collecting constant assignments, tracking the enclosing class and function
    ///     chain as it goes.
    /// </summary>
    /// <remarks>
    ///     Everything is collected first and judged afterwards, which is what makes
    ///     <c>global</c>/<c>nonlocal</c> fall out for free: those statements may sit after the assignment
    ///     they govern, or inside a conditional, so no decision taken mid-walk could account for them.
    /// </remarks>
    private sealed class ConstantCollector : PythonWalker
    {
        private readonly List<PythonConstantMeta> _candidates = [];
        private readonly PythonCommentIndex _comments;
        private readonly Dictionary<Statement, string> _docstrings = [];

        /// <summary>
        ///     Names a function declared belong to an outer scope, keyed by the scope that said so.
        ///     Assignments to these are writes to someone else's variable, not declarations.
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

        /// <summary>
        ///     Pairs each statement with the string literal that follows it, which is how Python attaches
        ///     documentation to an attribute. Siblings are only visible here, not from the assignment.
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

        /// <summary>
        ///     The constants found, with the assignments that only write to an outer scope's variable
        ///     removed. Call once the walk has finished.
        /// </summary>
        /// <returns>The surviving declarations, in source order.</returns>
        public PythonConstantMeta[] Collected() => _candidates
            .Where(candidate => !_namesOwnedByOuterScope.Contains((PathOf(candidate.Scope), candidate.Name)))
            .ToArray();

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

        /// <summary>
        ///     Notes a <c>global</c> declaration, which hands the named variables to module scope.
        /// </summary>
        public override bool Walk(GlobalStatement node)
        {
            NoteNamesOwnedByOuterScope(node.Names);
            return false;
        }

        /// <summary>
        ///     Notes a <c>nonlocal</c> declaration, which hands the named variables to an enclosing
        ///     function. Such a variable is written from an inner scope by design, so it is never a
        ///     constant wherever it is bound.
        /// </summary>
        public override bool Walk(NonlocalStatement node)
        {
            NoteNamesOwnedByOuterScope(node.Names);
            return false;
        }

        /// <summary>Records that the current scope does not own the given names.</summary>
        /// <param name="names">Names the declaration covers; one statement may list several.</param>
        /// <remarks>
        ///     Applies in a class body as much as in a function: <c>global FOO</c> there makes
        ///     <c>FOO = 5</c> write the module global rather than declare a class attribute. Only module
        ///     scope is exempt, where both statements are a no-op Python accepts silently - recording a
        ///     module-level <c>global FOO</c> would suppress the very <c>FOO = 5</c> beneath it.
        /// </remarks>
        private void NoteNamesOwnedByOuterScope(IList<string> names)
        {
            if (_scope.Count == 0)
                return;

            string scope = PathOf(_scope.Reverse().ToArray());

            foreach (string name in names)
                _namesOwnedByOuterScope.Add((scope, name));
        }

        /// <summary>Takes <c>NAME = value</c>. Chained and tuple targets are not single constants.</summary>
        public override bool Walk(AssignmentStatement node)
        {
            if (node.Left.Count == 1 && node.Left[0] is NameExpression target)
                TryAdd(node, target, node.Right, null);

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

        /// <summary>The dotted scope path used to key a name against the scope that declared it.</summary>
        /// <param name="scope">Scope chain, outermost first.</param>
        /// <returns>The dotted path; empty for module scope.</returns>
        private static string PathOf(ScriptScope[] scope) => string.Join('.', scope.Select(segment => segment.Name));

        /// <summary>Which single scope the walker is currently inside.</summary>
        private ScriptConstantScopes CurrentScope() => _scope.Count == 0
            ? ScriptConstantScopes.TopLevel
            : _scope.Peek().Kind switch
            {
                ScriptScopeKind.Method or ScriptScopeKind.Function => ScriptConstantScopes.Callable,
                _ => ScriptConstantScopes.Type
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

    /// <summary>
    ///     The assigned expression of a validation probe, if the probe is nothing but that one
    ///     assignment.
    /// </summary>
    /// <param name="tree">The parsed probe module.</param>
    /// <returns>The assigned expression, or null when the module holds anything else.</returns>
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
}
