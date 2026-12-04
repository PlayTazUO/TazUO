#nullable enable
using System.Collections.Generic;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace ClassicUO.LegionScripting.Analysis.CSharp;

/// <summary>
///     Pulls the comments attached to a C# declaration out of its surrounding trivia.
/// </summary>
internal static partial class CSharpTriviaReader
{
    /// <summary>The comment, if any, sitting on the same line after a declaration.</summary>
    /// <param name="declaration">Node whose trailing trivia to read.</param>
    /// <returns>The comment with its markers stripped, or null.</returns>
    public static string? ReadTrailingComment(SyntaxNode declaration)
    {
        foreach (SyntaxTrivia trivia in declaration.GetTrailingTrivia())
            if (IsComment(trivia))
                return Normalize(trivia.ToString());

        return null;
    }

    /// <summary>
    ///     The contiguous comment block immediately above a declaration, in reading order.
    /// </summary>
    /// <param name="declaration">Node whose leading trivia to read.</param>
    /// <param name="docComment">The documentation comment found in that block, or null.</param>
    /// <returns>The plain comments in the block, documentation excluded.</returns>
    /// <remarks>
    ///     Leading trivia reaches back past anything that happens to precede the declaration, so a blank
    ///     line is treated as the boundary - two consecutive end-of-line trivia with no comment between
    ///     them. Without that cutoff a comment describing something far above gets attributed here.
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

    private static bool IsComment(SyntaxTrivia trivia) =>
        trivia.IsKind(SyntaxKind.SingleLineCommentTrivia) ||
        trivia.IsKind(SyntaxKind.MultiLineCommentTrivia) ||
        IsDocComment(trivia);

    private static bool IsDocComment(SyntaxTrivia trivia) =>
        trivia.IsKind(SyntaxKind.SingleLineDocumentationCommentTrivia) ||
        trivia.IsKind(SyntaxKind.MultiLineDocumentationCommentTrivia);

    /// <summary>Strips comment markers and per-line leading noise, leaving the prose.</summary>
    private static string Normalize(string raw)
    {
        string text = raw.Trim();

        if (text.StartsWith("/*"))
        {
            text = text.Substring(2);

            if (text.EndsWith("*/"))
                text = text.Substring(0, text.Length - 2);
        }

        return CommentMarkerRegex().Replace(text, string.Empty).Trim();
    }

    /// <summary>
    ///     Flattens a documentation comment's XML so a tooltip shows prose rather than markup. Crude by
    ///     design: the markup is only ever displayed, never round-tripped.
    /// </summary>
    private static string StripXmlTags(string text) => XmlTagRegex().Replace(text, string.Empty).Trim();

    [GeneratedRegex(@"^[ \t]*(?:///?|\*)[ \t]?", RegexOptions.Multiline | RegexOptions.CultureInvariant)]
    private static partial Regex CommentMarkerRegex();

    [GeneratedRegex(@"</?[^<>]+>", RegexOptions.CultureInvariant)]
    private static partial Regex XmlTagRegex();
}
