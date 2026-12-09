#nullable enable
using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace ClassicUO.LegionScripting.Analysis.CSharp;

/// <summary>Pulls the comments attached to a C# declaration out of its surrounding trivia</summary>
internal static partial class CSharpTriviaReader
{
    /// <summary>The comment, if any, sitting on the same line after a declaration</summary>
    /// <param name="declaration">Node whose trailing trivia to read</param>
    /// <returns>The comment with its markers stripped, or null</returns>
    public static string? ReadTrailingComment(SyntaxNode declaration)
    {
        foreach (SyntaxTrivia trivia in declaration.GetTrailingTrivia())
            if (IsComment(trivia))
                return Normalize(trivia.ToString());

        return null;
    }

    /// <summary>The contiguous comment block immediately above a declaration, in reading order</summary>
    /// <param name="declaration">Node whose leading trivia to read</param>
    /// <param name="docComment">The documentation comment found in that block, or null</param>
    /// <returns>The plain comments in the block, documentation excluded</returns>
    /// <remarks>
    ///     Leading trivia reaches back past anything preceding the declaration, so a blank line is the
    ///     boundary - two end-of-line trivia with no comment between. Without that cutoff, a comment
    ///     describing something far above gets attributed here.
    /// </remarks>
    public static string[] ReadLeadingComments(SyntaxNode declaration, out string? docComment)
    {
        docComment = null;

        var comments = new List<string>();
        SyntaxTriviaList leading = declaration.GetLeadingTrivia();
        int consecutiveNewlines = 0;

        for (int i = leading.Count - 1; i >= 0; i--)
        {
            SyntaxTrivia trivia = leading[i];

            if (trivia.IsKind(SyntaxKind.WhitespaceTrivia))
                continue;

            if (trivia.IsKind(SyntaxKind.EndOfLineTrivia))
            {
                if (++consecutiveNewlines >= 2)
                    break;

                continue;
            }

            if (IsDocComment(trivia))
            {
                consecutiveNewlines = 0;
                docComment ??= StripXmlTags(Normalize(trivia.ToString()));
                continue;
            }

            if (!IsComment(trivia))
                break;

            consecutiveNewlines = 0;
            comments.Insert(0, Normalize(trivia.ToString()));
        }

        return comments.ToArray();
    }

    /// <summary>Whether a trivia is any kind of comment, documentation included</summary>
    /// <param name="trivia">Trivia to test</param>
    /// <returns>True for a comment</returns>
    private static bool IsComment(SyntaxTrivia trivia) =>
        trivia.IsKind(SyntaxKind.SingleLineCommentTrivia) ||
        trivia.IsKind(SyntaxKind.MultiLineCommentTrivia) ||
        IsDocComment(trivia);

    /// <summary>Whether a trivia is a documentation comment</summary>
    /// <param name="trivia">Trivia to test</param>
    /// <returns>True for a <c>///</c> or <c>/** */</c> comment</returns>
    private static bool IsDocComment(SyntaxTrivia trivia) =>
        trivia.IsKind(SyntaxKind.SingleLineDocumentationCommentTrivia) ||
        trivia.IsKind(SyntaxKind.MultiLineDocumentationCommentTrivia);

    /// <summary>Strips comment markers and per-line leading noise, leaving the prose</summary>
    /// <param name="raw">Comment trivia as written</param>
    /// <returns>The prose</returns>
    private static string Normalize(string raw)
    {
        string text = raw.Trim();

        if (text.StartsWith("/*", StringComparison.Ordinal))
        {
            text = text[2..];

            if (text.EndsWith("*/", StringComparison.Ordinal))
                text = text[..^2];
        }

        return CommentMarkerRegex().Replace(text, string.Empty).Trim();
    }

    /// <summary>Flattens a documentation comment's XML so a tooltip shows prose rather than markup</summary>
    /// <param name="text">Normalized comment text</param>
    /// <returns>The text without tags</returns>
    /// <remarks>Crude by design - the markup is only displayed, never round-tripped</remarks>
    private static string StripXmlTags(string text) => XmlTagRegex().Replace(text, string.Empty).Trim();

    [GeneratedRegex(@"^[ \t]*(?:///?|\*)[ \t]?", RegexOptions.Multiline | RegexOptions.CultureInvariant)]
    private static partial Regex CommentMarkerRegex();

    [GeneratedRegex(@"</?[^<>]+>", RegexOptions.CultureInvariant)]
    private static partial Regex XmlTagRegex();
}
