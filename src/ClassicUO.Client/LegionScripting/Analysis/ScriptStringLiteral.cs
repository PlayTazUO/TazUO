#nullable enable
using System;

namespace ClassicUO.LegionScripting.Analysis;

/// <summary>
///     Takes a string literal apart into its delimiters and its content, so an editor can show the text
///     rather than the quoting. Shared by both languages: the quoting styles overlap enough that one
///     scanner covers single, double and tripled quotes plus literal prefixes.
/// </summary>
internal static class ScriptStringLiteral
{
    /// <summary>
    ///     Peels a literal's delimiters off its content. A literal it cannot take apart is left whole -
    ///     the user then edits the quotes too, which is clumsy but never wrong.
    /// </summary>
    /// <param name="literal">Literal source text, delimiters included.</param>
    /// <param name="prefix">Opening delimiter with any prefix characters, or empty.</param>
    /// <param name="content">Text between the delimiters, verbatim; escapes stay escaped.</param>
    /// <param name="suffix">Closing delimiter, or empty.</param>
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

        // A literal made of nothing but quotes is an empty string, so the whole run is both delimiters.
        int delimiterLength = quoteStart + run == literal.Length ? run / 2 : Math.Min(run, 3);

        if (delimiterLength == 0 || quoteStart + 2 * delimiterLength > literal.Length)
            return;

        int contentStart = quoteStart + delimiterLength;
        int contentLength = literal.Length - contentStart - delimiterLength;

        if (contentLength < 0)
            return;

        // Reject anything whose tail is not the delimiter we assumed - an exotic raw-string form, for
        // instance - rather than guessing at it.
        for (int i = 0; i < delimiterLength; i++)
            if (literal[literal.Length - 1 - i] != quote)
                return;

        prefix = literal.Substring(0, contentStart);
        content = literal.Substring(contentStart, contentLength);
        suffix = literal.Substring(literal.Length - delimiterLength);
    }

    /// <summary>Characters that may precede a literal's opening quote in either language.</summary>
    private static bool IsPrefixChar(char candidate) => candidate is '@' or '$' || char.IsAsciiLetter(candidate);
}
