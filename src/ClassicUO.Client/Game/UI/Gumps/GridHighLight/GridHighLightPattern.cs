#nullable enable
using System;
using System.Text.RegularExpressions;
using ClassicUO.Utility;

namespace ClassicUO.Game.UI.Gumps.GridHighLight
{
    /// <summary>
    /// One grid-highlight config string. Plain text matches literally (trimmed, case-insensitive);
    /// a leading <c>$</c> makes the remainder a case-insensitive regular expression. Regexes are
    /// compiled once through <see cref="RegexHelper"/>, and an invalid pattern degrades to never
    /// matching instead of throwing from the matching loop.
    /// </summary>
    internal readonly struct GridHighlightPattern
    {
        private const char RegexPrefix = '$';
        private const RegexOptions MatchOptions = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;

        private readonly string? _literal;
        private readonly Regex? _regex;

        private GridHighlightPattern(string? literal, Regex? regex)
        {
            _literal = literal;
            _regex = regex;
        }

        /// <summary>Whether <paramref name="raw"/> is a regex rule (non-empty and starting with <c>$</c>).</summary>
        public static bool IsRegex(string? raw) => !string.IsNullOrEmpty(raw) && raw[0] == RegexPrefix;

        /// <summary>Whether this pattern is a regex rule rather than a literal.</summary>
        public bool IsRegexRule => _regex != null;

        /// <summary>
        /// Parses a raw config string. Regex bodies are used verbatim (lowercasing would corrupt
        /// escapes such as <c>\D</c>); literals are trimmed.
        /// </summary>
        public static GridHighlightPattern Parse(string? raw)
        {
            raw ??= string.Empty;

            return IsRegex(raw)
                ? new GridHighlightPattern(null, RegexHelper.GetRegex(raw.Substring(1), MatchOptions))
                : new GridHighlightPattern(raw.Trim(), null);
        }

        /// <summary>
        /// Matches one value: case-insensitive equality for literals, or an unanchored regex search
        /// (the config author anchors with <c>^</c>/<c>$</c> when needed).
        /// </summary>
        public bool IsMatch(string? candidate) =>
            _regex != null
                ? _regex.IsMatch(candidate ?? string.Empty)
                : string.Equals(candidate, _literal, StringComparison.OrdinalIgnoreCase);

        /// <summary>
        /// Substring match: either input containing the literal, or a regex search against either
        /// input. Checking both lets a regex target text that normalization strips from the name
        /// (such as values) without the literal rules doing so.
        /// </summary>
        public bool MatchesEither(string? candidate, string? alternate)
        {
            if (_regex != null)
                return _regex.IsMatch(candidate ?? string.Empty) || _regex.IsMatch(alternate ?? string.Empty);

            return (candidate?.Contains(_literal!, StringComparison.OrdinalIgnoreCase) ?? false) ||
                   (alternate?.Contains(_literal!, StringComparison.OrdinalIgnoreCase) ?? false);
        }
    }
}
