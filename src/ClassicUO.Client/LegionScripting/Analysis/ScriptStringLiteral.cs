#nullable enable
using System;

namespace ClassicUO.LegionScripting.Analysis;

/// <summary>
///     Takes a string literal apart into its delimiters and content, so an editor can show the text
///     rather than the quoting. One scanner covers both languages - single, double and tripled quotes
///     plus literal prefixes.
/// </summary>
internal static class ScriptStringLiteral
{
    /// <summary>Peels a literal's delimiters off its content</summary>
    /// <param name="literal">Literal source text, delimiters included</param>
    /// <param name="prefix">Opening delimiter with any prefix characters, or empty</param>
    /// <param name="content">Text between the delimiters, verbatim; escapes stay escaped</param>
    /// <param name="suffix">Closing delimiter, or empty</param>
    /// <remarks>
    ///     A literal it cannot take apart is left whole - the user then edits the quotes too, which is
    ///     clumsy but never wrong.
    /// </remarks>
    public static void Split(string literal, out string prefix, out string content, out string suffix)
    {
        prefix = string.Empty;
        content = literal;
        suffix = string.Empty;

        int quoteStart = 0;

        while (quoteStart < literal.Length && IsPrefixChar(literal[quoteStart]))
            quoteStart++;

        if (quoteStart >= literal.Length)
            return;

        char quote = literal[quoteStart];

        if (quote != '"' && quote != '\'')
            return;

        int run = 0;

        while (quoteStart + run < literal.Length && literal[quoteStart + run] == quote)
            run++;

        // A literal of nothing but quotes is an empty string, so the run splits into both delimiters.
        int delimiterLength = quoteStart + run == literal.Length ? run / 2 : Math.Min(run, 3);

        if (delimiterLength == 0 || quoteStart + 2 * delimiterLength > literal.Length)
            return;

        int contentStart = quoteStart + delimiterLength;
        int contentLength = literal.Length - contentStart - delimiterLength;

        if (contentLength < 0)
            return;

        // Reject a tail that is not the delimiter we assumed (an exotic raw-string form, say) rather
        // than guessing.
        for (int i = 0; i < delimiterLength; i++)
            if (literal[literal.Length - 1 - i] != quote)
                return;

        prefix = literal.Substring(0, contentStart);
        content = literal.Substring(contentStart, contentLength);
        suffix = literal.Substring(literal.Length - delimiterLength);
    }

    /// <summary>Characters that may precede a literal's opening quote in either language</summary>
    /// <param name="candidate">Character to test</param>
    /// <returns>True when it may be part of a literal prefix</returns>
    private static bool IsPrefixChar(char candidate) => candidate is '@' or '$' || char.IsAsciiLetter(candidate);
}
