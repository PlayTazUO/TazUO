#nullable enable

using System;
using System.Collections.Generic;
using System.Text;
using ClassicUO.Game.Data;
using ClassicUO.IO;

namespace ClassicUO.Network.PacketHandlers;

/// <summary>
/// A received property list, detached from the packet buffer and from main-thread state
/// </summary>
/// <param name="Entries">The packet's cliloc entries, still encoded</param>
/// <param name="Version">The client version</param>
/// <param name="PlayerStrength">The player's strength when the packet arrived</param>
internal sealed record OplRequest(byte[] Entries, Utility.ClientVersion Version, int PlayerStrength);

/// <summary>
/// A processed property list
/// </summary>
/// <param name="Name">The first line</param>
/// <param name="Data">The remaining lines, separated by newlines</param>
/// <param name="NameCliloc">The cliloc of the name, or 0 for an empty list</param>
/// <param name="Clilocs">The cliloc of every line, name included, or <see langword="null"/> for an empty list</param>
/// <param name="Weight">The weight in stones, or <see langword="null"/> when the list carries none</param>
internal sealed record OplResult(string Name, string Data, int NameCliloc, int[]? Clilocs, double? Weight);

/// <summary>
/// Turns property list packets into text. Pure, so it can run on any thread.
/// </summary>
internal static class OplProcessor
{
    /// <summary>
    /// Translates a cliloc, as <see cref="Assets.ClilocLoader.Translate"/> does
    /// </summary>
    /// <param name="cliloc">The cliloc ID</param>
    /// <param name="argument">The tab-separated arguments</param>
    /// <param name="capitalize">Whether to capitalize every word</param>
    /// <returns>The text, or <see langword="null"/> when the cliloc is unknown</returns>
    public delegate string? Translator(int cliloc, string argument, bool capitalize);

    /// <summary>
    /// Processes a property list.
    /// </summary>
    /// <param name="request">The list to process</param>
    /// <param name="translate">Translates the clilocs; called on the current thread</param>
    /// <returns>The processed list; entries with an unknown cliloc are left out</returns>
    public static OplResult Process(OplRequest request, Translator translate)
    {
        List<Line> lines = ReadLines(request, translate, out double? weight);

        if (lines.Count == 0)
            return new OplResult(string.Empty, string.Empty, 0, null, null);

        var data = new StringBuilder();
        int[] clilocs = new int[lines.Count];
        clilocs[0] = lines[0].Cliloc;

        for (int i = 1; i < lines.Count; i++)
        {
            clilocs[i] = lines[i].Cliloc;

            if (data.Length != 0)
                data.Append('\n');

            data.Append(lines[i].Text);
        }

        string text = data.ToString();
        Line name = lines[0];

        return new OplResult(
            name.Text,
            text,
            name.ArgumentCliloc > 0 ? name.ArgumentCliloc : name.Cliloc,
            clilocs,
            weight ?? ItemWeightParser.ParseText(text)
        );
    }

    private static List<Line> ReadLines(OplRequest request, Translator translate, out double? weight)
    {
        var lines = new List<Line>();
        var reader = new StackDataReader(request.Entries);
        weight = null;

        while (reader.Position < reader.Length)
        {
            int cliloc = (int)reader.ReadUInt32BE();

            if (cliloc == 0)
                break;

            ushort length = reader.ReadUInt16BE();
            string argument = length != 0 ? reader.ReadUnicodeLE(length / 2) : string.Empty;
            string? text = translate(cliloc, argument, true);

            if (text == null)
                continue;

            weight ??= ItemWeightParser.ParseArgument(cliloc, argument);
            text = Colorize(cliloc, argument, text, request);

            // A repeated line keeps only its last position
            int duplicate = lines.FindIndex(line => line.Cliloc == cliloc && line.Text == text);

            if (duplicate >= 0)
                lines.RemoveAt(duplicate);

            lines.Add(new Line(cliloc, text, GetArgumentCliloc(argument)));
        }

        return lines;
    }

    private static int GetArgumentCliloc(string argument)
    {
        string[] parts = argument.Split('#', StringSplitOptions.RemoveEmptyEntries);

        return parts.Length == 2 && int.TryParse(parts[1], out int cliloc) ? cliloc : 0;
    }

    // hardcoded colors lol
    private static string Colorize(int cliloc, string argument, string text, OplRequest request)
    {
        string? color = cliloc switch
        {
            1080418 when request.Version >= Utility.ClientVersion.CV_60143 => "#40a4fe",
            1061170 when int.TryParse(argument, out int strength) && request.PlayerStrength < strength => "#FF0000",
            1062613 => "#FFCC33",
            1159561 => "#b66dff",
            _ => null
        };

        return color == null ? text : $"<basefont color={color}>{text}</basefont>";
    }

    private readonly record struct Line(int Cliloc, string Text, int ArgumentCliloc);
}
