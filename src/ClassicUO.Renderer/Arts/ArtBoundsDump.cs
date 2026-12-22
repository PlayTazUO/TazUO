#nullable enable

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using ClassicUO.Utility.Logging;
using Microsoft.Xna.Framework;

namespace ClassicUO.Renderer.Arts
{
    /// <summary>
    ///     Debug aid: prints an art sprite as a character grid, shaded by whether each pixel falls
    ///     inside the bounds computed for it, so the rect can be checked against the pixels it is
    ///     meant to enclose. Any opaque pixel outside the rect is a bug and is flagged.
    /// </summary>
    /// <remarks>
    ///     What to dump comes from <see cref="Filter" />, which <c>TAZUO_ART_BOUNDS_DUMP</c> overrides
    ///     when set: a comma-separated list of graphic IDs (decimal or <c>0x</c>) and <c>lo-hi</c>
    ///     ranges, <c>*</c> for the first <see cref="WildcardLimit" /> sprites loaded, or empty to
    ///     dump nothing. IDs are the art's own, without the 0x4000 offset. Goes to stdout and to
    ///     <see cref="LogFileName" /> beside the executable, since a windowed build may have no
    ///     console attached.
    /// </remarks>
    internal static class ArtBoundsDump
    {
        // What to dump. A const rather than only an environment variable because a launcher, IDE run
        // configuration or wrapper script will not always pass one through. Blank this to go quiet.
        private const string Filter = "*";

        private const string EnvironmentVariable = "TAZUO_ART_BOUNDS_DUMP";
        private const string LogFileName = "art_bounds_dump.log";

        // One screen of output per sprite is plenty; a wildcard run would otherwise scroll away
        // everything it printed.
        private const int WildcardLimit = 10;

        // Each pixel costs two cells, and the terminal still has to show the whole row.
        private const int MaxSide = 72;

        private const string Reset = "\u001b[0m";
        private const string OpaqueInside = "\u001b[42;30m";
        private const string OpaqueOutside = "\u001b[41;97m";
        private const string EmptyInside = "\u001b[100;37m";

        private static readonly object WriteLock = new();
        private static readonly List<(uint Low, uint High)> Wanted = [];
        private static bool _wildcard;
        private static bool _parsed;
        private static int _dumped;

        /// <summary>Prints one sprite's grid, if it is one of the graphics asked for.</summary>
        /// <param name="idx">Art graphic ID, without the 0x4000 offset.</param>
        /// <param name="width">Sprite width.</param>
        /// <param name="height">Sprite height.</param>
        /// <param name="pixels">Sprite pixels, row-major, 0 where transparent.</param>
        /// <param name="bounds">The bounds computed for this sprite.</param>
        public static void Dump(uint idx, int width, int height, ReadOnlySpan<uint> pixels, Rectangle bounds)
        {
            // Membership last: it counts against WildcardLimit, so an unusable sprite must not spend
            // one of the slots.
            if (width <= 0 || height <= 0 || pixels.Length < width * height || !ShouldDump(idx))
            {
                return;
            }

            var text = new StringBuilder();
            text.Append($"\nart 0x{idx:X4} ({width}x{height}) bounds X={bounds.X} Y={bounds.Y} ")
                .Append($"W={bounds.Width} H={bounds.Height} -> covers x {bounds.Left}..{bounds.Right - 1}, ")
                .Append($"y {bounds.Top}..{bounds.Bottom - 1}\n")
                .Append($"  {OpaqueInside}##{Reset} pixel inside   {OpaqueOutside}!!{Reset} pixel OUTSIDE (bug)   ")
                .Append($"{EmptyInside}..{Reset} empty inside   '  ' empty outside\n");

            int escaped = 0;
            int opaque = 0;
            int minX = width, minY = height, maxX = -1, maxY = -1;

            for (int y = 0; y < Math.Min(height, MaxSide); y++)
            {
                string? current = null;

                for (int x = 0; x < Math.Min(width, MaxSide); x++)
                {
                    bool isOpaque = pixels[(y * width) + x] != 0;
                    bool isInside = bounds.Contains(x, y);

                    if (isOpaque)
                    {
                        opaque++;
                        minX = Math.Min(minX, x);
                        maxX = Math.Max(maxX, x);
                        minY = Math.Min(minY, y);
                        maxY = Math.Max(maxY, y);

                        if (!isInside)
                        {
                            escaped++;
                        }
                    }

                    string colour = isOpaque
                        ? isInside ? OpaqueInside : OpaqueOutside
                        : isInside ? EmptyInside : Reset;

                    if (colour != current)
                    {
                        text.Append(colour);
                        current = colour;
                    }

                    text.Append(isOpaque ? isInside ? "##" : "!!" : isInside ? ".." : "  ");
                }

                text.Append(Reset).Append('\n');
            }

            if (width > MaxSide || height > MaxSide)
            {
                text.Append($"  (clipped to {MaxSide}x{MaxSide}; counts below cover the clipped area only)\n");
            }

            text.Append($"  {opaque} pixels, tightest fit X={minX} Y={minY} W={maxX - minX + 1} H={maxY - minY + 1}\n")
                .Append(escaped == 0
                    ? "  bounds enclose every pixel\n"
                    : $"  {escaped} pixel(s) fall OUTSIDE the bounds\n");

            Write(text.ToString());
        }

        private static bool ShouldDump(uint idx)
        {
            lock (WriteLock)
            {
                if (!_parsed)
                {
                    string? environment = Environment.GetEnvironmentVariable(EnvironmentVariable);
                    string setting = string.IsNullOrWhiteSpace(environment) ? Filter : environment;
                    string source = string.IsNullOrWhiteSpace(environment) ? "ArtBoundsDump.Filter" : EnvironmentVariable;

                    Parse(setting);
                    _parsed = true;

                    if (!string.IsNullOrWhiteSpace(setting))
                    {
                        Write(_wildcard || Wanted.Count > 0
                            ? $"\nart bounds dump armed from {source}='{setting}', logging to {LogPath}\n"
                            : $"\nart bounds dump: {source}='{setting}' matched no graphic ID; "
                              + "expected 0x1234, 1234 or 0x10-0x20\n");
                    }
                }

                if (_wildcard)
                {
                    return _dumped++ < WildcardLimit;
                }

                foreach ((uint low, uint high) in Wanted)
                {
                    if (idx >= low && idx <= high)
                    {
                        return true;
                    }
                }

                return false;
            }
        }

        private static string LogPath => Path.Combine(AppContext.BaseDirectory, LogFileName);

        /// <summary>Mirrors the text to stdout and to the log file, so neither sink losing it matters.</summary>
        private static void Write(string text)
        {
            lock (WriteLock)
            {
                Console.Out.Write(text);
                Console.Out.Flush();

                try
                {
                    File.AppendAllText(LogPath, StripColour(text));
                }
                catch (Exception e)
                {
                    Log.Warn($"Could not write {LogPath}: {e.Message}");
                }
            }
        }

        /// <summary>
        /// Drops the ANSI sequences, for a file that nothing will interpret them. The glyphs alone
        /// still say which of the four states each cell is in.
        /// </summary>
        private static string StripColour(string text)
        {
            var plain = new StringBuilder(text.Length);

            for (int i = 0; i < text.Length; i++)
            {
                if (text[i] != '\u001b')
                {
                    plain.Append(text[i]);
                    continue;
                }

                // Skip to the end of the escape sequence: ESC [ digits/semicolons m
                while (i < text.Length && text[i] != 'm')
                {
                    i++;
                }
            }

            return plain.ToString();
        }

        private static void Parse(string? setting)
        {
            if (string.IsNullOrWhiteSpace(setting))
            {
                return;
            }

            foreach (string entry in setting.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                if (entry == "*")
                {
                    _wildcard = true;
                    return;
                }

                string[] parts = entry.Split('-', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

                if (parts.Length is 1 or 2 && TryParseId(parts[0], out uint low))
                {
                    uint high = low;

                    if (parts.Length == 2 && !TryParseId(parts[1], out high))
                    {
                        continue;
                    }

                    Wanted.Add((Math.Min(low, high), Math.Max(low, high)));
                }
            }
        }

        private static bool TryParseId(string text, out uint value) =>
            text.StartsWith("0x", StringComparison.OrdinalIgnoreCase)
                ? uint.TryParse(text.AsSpan(2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out value)
                : uint.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out value);
    }
}
