#nullable enable
using System.Collections.Generic;
using IronPython.Compiler;
using Microsoft.Scripting;
using Microsoft.Scripting.Hosting;
using Microsoft.Scripting.Hosting.Providers;
using TokenKind = IronPython.Compiler.TokenKind;

namespace ClassicUO.LegionScripting.Analysis.Python;

/// <summary>Where every comment in a Python module sits, keyed by line</summary>
/// <remarks>
///     The IronPython AST discards comments, so they come from a second pass with a tokenizer in
///     verbatim mode - the only mode that emits comment tokens. Using the tokenizer rather than scanning
///     for <c>#</c> is what keeps a <c>#</c> inside a string literal from reading as a comment.
/// </remarks>
internal sealed class PythonCommentIndex
{
    private readonly Dictionary<int, string> _ownLine = [];
    private readonly Dictionary<int, string> _trailing = [];

    private PythonCommentIndex()
    {
    }

    /// <summary>Indexes every comment in the source</summary>
    /// <param name="engine">Engine used only to build a source unit; no code is executed</param>
    /// <param name="source">Full module source, as a single string</param>
    /// <param name="lines">The same source split into lines, used to tell own-line from trailing</param>
    /// <returns>The index; empty if tokenizing fails</returns>
    public static PythonCommentIndex Build(ScriptEngine engine, string source, string[] lines)
    {
        var index = new PythonCommentIndex();
        Tokenizer tokenizer = CreateTokenizer(engine, source);

        while (true)
        {
            Token token = tokenizer.GetNextToken();

            if (token.Kind == TokenKind.EndOfFile)
                break;

            if (token is not CommentToken comment)
                continue;

            // Tokenizer locations are 1-based on both axes.
            int line = tokenizer.IndexToLocation(tokenizer.TokenSpan.Start).Line - 1;

            if (line < 0 || line >= lines.Length)
                continue;

            string text = Normalize(comment.Comment);

            if (lines[line].TrimStart().StartsWith('#'))
                index._ownLine[line] = text;
            else
                index._trailing[line] = text;
        }

        return index;
    }

    /// <summary>Whether a snippet holds a comment</summary>
    /// <param name="engine">Engine used only to build a source unit; no code is executed</param>
    /// <param name="source">Snippet to scan</param>
    /// <returns>True when a comment is present</returns>
    /// <remarks>A comment runs to the end of its line, so splicing one in swallows whatever followed</remarks>
    public static bool ContainsComment(ScriptEngine engine, string source)
    {
        Tokenizer tokenizer = CreateTokenizer(engine, source);

        while (true)
        {
            Token token = tokenizer.GetNextToken();

            if (token.Kind == TokenKind.EndOfFile)
                return false;

            if (token is CommentToken)
                return true;
        }
    }

    /// <summary>A tokenizer positioned at the start of the source, in the only mode that emits comments</summary>
    /// <param name="engine">Engine used only to build a source unit; no code is executed</param>
    /// <param name="source">Source to tokenize</param>
    /// <returns>The tokenizer</returns>
    private static Tokenizer CreateTokenizer(ScriptEngine engine, string source)
    {
        ScriptSource script = engine.CreateScriptSourceFromString(source, SourceCodeKind.File);
        var tokenizer = new Tokenizer(ErrorSink.Null, new PythonCompilerOptions { Verbatim = true });
        tokenizer.Initialize(HostingHelpers.GetSourceUnit(script));

        return tokenizer;
    }

    /// <summary>The comment sitting after code on a line, if any</summary>
    /// <param name="line">Zero-based line index</param>
    /// <returns>The comment text, or null</returns>
    public string? TrailingOn(int line) => _trailing.GetValueOrDefault(line);

    /// <summary>The unbroken run of comment-only lines directly above a line, in reading order</summary>
    /// <param name="line">Zero-based line index of the declaration</param>
    /// <returns>The comments above it; empty if the line above is not a comment</returns>
    /// <remarks>A blank line ends the run, so a comment describing something further up is excluded</remarks>
    public string[] BlockAbove(int line)
    {
        var block = new List<string>();

        for (int above = line - 1; above >= 0 && _ownLine.TryGetValue(above, out string? text); above--)
            block.Insert(0, text);

        return block.ToArray();
    }

    /// <summary>Strips the leading hashes and surrounding whitespace, leaving the prose</summary>
    /// <param name="raw">Comment text as written</param>
    /// <returns>The prose</returns>
    private static string Normalize(string raw) => raw.TrimStart('#').Trim();
}
