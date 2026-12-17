#nullable enable
using System;
using ClassicUO.Game.Managers;
using ClassicUO.Game.UI.MyraWindows.Widgets;
using ClassicUO.Utility;
using Myra.Graphics2D.UI;

namespace ClassicUO.Game.UI.MyraWindows.Widgets.Assistant.Agents;

/// <summary>
/// Draft field text for <see cref="AgentEntryDialog"/>. Held on the window's
/// <see cref="QuickOptionsWindow.State"/> so typed values are readable while the dialog is open.
/// </summary>
public sealed class AgentEntryDraft
{
    public string Name { get; set; } = string.Empty;
    public string Graphic { get; set; } = string.Empty;
    public string Hue { get; set; } = string.Empty;
    public string Regex { get; set; } = string.Empty;
    public string Max { get; set; } = string.Empty;
}

/// <summary>Field labels, tooltips and button text for <see cref="AgentEntryDialog"/>.</summary>
public sealed class AgentEntryDialogLabels
{
    public string Name { get; init; } = "Name:";
    public string NameTooltip { get; init; } = "Display name for this entry.";
    public string Graphic { get; init; } = "Graphic:";
    public string GraphicTooltip { get; init; } = "Graphic ID (-1 = any).";
    public string Hue { get; init; } = "Hue:";
    public string HueTooltip { get; init; } = "Hue (-1 = any).";
    public string Regex { get; init; } = "Regex:";
    public string RegexTooltip { get; init; } = "Regex to match against item name and properties. (optional)";
    public string Max { get; init; } = "Max:";
    public string MaxTooltip { get; init; } = "Max matching items to keep in the destination container. 0 = no limit.";
    public string Add { get; init; } = "Add";
    public string Cancel { get; init; } = "Cancel";
}

/// <summary>Parsed values from <see cref="AgentEntryDialog"/>.</summary>
/// <param name="Name">Display name, possibly empty.</param>
/// <param name="Graphic">Graphic ID as typed; <c>-1</c> means any.</param>
/// <param name="Hue">Parsed hue; <see cref="ushort.MaxValue"/> means any.</param>
/// <param name="Regex">Validated regex, possibly empty.</param>
/// <param name="MaxAmount">Maximum kept in the destination; 0 means no limit.</param>
public readonly record struct AgentEntryValues(string Name, int Graphic, ushort Hue, string Regex, int MaxAmount);

/// <summary>
/// Add-entry form shared by the auto loot and scavenger panels. Opens in its own
/// <see cref="QuickOptionsWindow"/> instead of an inline row so the assistant window stays uncluttered.
/// </summary>
public static class AgentEntryDialog
{
    /// <summary>
    /// Shows the dialog, or focuses the already-open one with the same <paramref name="title"/>.
    /// <paramref name="onSubmit"/> runs only after the form validates, and receives the action that
    /// closes the dialog; the handler calls it after the entry is actually added, so cancelling a
    /// follow-up confirmation leaves the form filled in.
    /// </summary>
    /// <param name="title">Window title, also used to find an existing instance.</param>
    /// <param name="labels">Field labels and button text.</param>
    /// <param name="defaultHue">Hue used when the hue field can't be parsed.</param>
    /// <param name="invalidRegexMessage">Message printed and field cleared when the regex is invalid.</param>
    /// <param name="onSubmit">Adds the entry using the parsed values; call the supplied action once added.</param>
    public static void Show(
        string title,
        AgentEntryDialogLabels labels,
        ushort defaultHue,
        string invalidRegexMessage,
        Action<AgentEntryValues, Action> onSubmit
    )
    {
        QuickOptionsWindow? existing = QuickOptionsWindow.GetExisting(title);
        if (existing != null)
        {
            existing.CenterInScreen();
            existing.BringOnTop();

            return;
        }

        var draft = new AgentEntryDraft();
        var window = new QuickOptionsWindow(title) { State = draft };
        MyraInputBox? regexInput = null;

        window.AddInput(labels.Name, draft.Name, value => draft.Name = value, 200, labels.NameTooltip);
        window.AddInput(labels.Graphic, draft.Graphic, value => draft.Graphic = value, 120, labels.GraphicTooltip);
        window.AddInput(labels.Hue, draft.Hue, value => draft.Hue = value, 120, labels.HueTooltip);
        window.AddInput(
            labels.Regex,
            draft.Regex,
            value => draft.Regex = value,
            260,
            labels.RegexTooltip,
            configure: input => regexInput = input
        );
        window.AddInput(labels.Max, draft.Max, value => draft.Max = value, 120, labels.MaxTooltip);

        var buttons = new HorizontalStackPanel { Spacing = 8 };

        buttons.Widgets.Add(new MyraButton(labels.Add, () =>
        {
            if (!TryBuildValues(draft, defaultHue, invalidRegexMessage, regexInput, out AgentEntryValues values))
                return;

            onSubmit(values, window.Dispose);
        }));
        buttons.Widgets.Add(new MyraButton(labels.Cancel, window.Dispose));

        window.AddWidget(buttons);
    }

    private static bool TryBuildValues(
        AgentEntryDraft draft,
        ushort defaultHue,
        string invalidRegexMessage,
        MyraInputBox? regexInput,
        out AgentEntryValues values
    )
    {
        values = default;

        if (!StringHelper.TryParseInt(draft.Graphic, out int graphic))
            return false;

        if (graphic < -1 || graphic > ushort.MaxValue)
            return false;

        if (!MyraInputBox.TryParseHue(draft.Hue, out ushort hue))
            hue = defaultHue;

        if (!RegexHelper.IsValid(draft.Regex))
        {
            GameActions.Print(invalidRegexMessage, Constants.HUE_ERROR);
            draft.Regex = string.Empty;

            if (regexInput != null)
                regexInput.Text = string.Empty;

            return false;
        }

        int maxAmount = int.TryParse(draft.Max, out int parsedMax) && parsedMax >= 0 ? parsedMax : 0;
        values = new AgentEntryValues(draft.Name, graphic, hue, draft.Regex, maxAmount);

        return true;
    }
}
