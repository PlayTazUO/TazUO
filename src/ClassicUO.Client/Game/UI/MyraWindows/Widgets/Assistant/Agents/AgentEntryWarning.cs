#nullable enable
using System;
using ClassicUO.Configuration;
using ClassicUO.Game.Managers;
using ClassicUO.Game.UI.MyraWindows;

namespace ClassicUO.Game.UI.MyraWindows.Widgets.Assistant.Agents;

/// <summary>
/// Confirmation gate shared by the auto loot and scavenger panels before an entry is added.
/// </summary>
public static class AgentEntryWarning
{
    /// <summary>
    /// Adds the entry immediately when it is filtered. When the entry matches every item (any graphic,
    /// any hue, no regex) the user is asked to confirm first, since such an entry sweeps up everything
    /// the agent inspects.
    /// </summary>
    /// <param name="matchesAllItems">
    /// Result of the entry type's <c>MatchesAllItems</c> check, computed from the values about to be added.
    /// </param>
    /// <param name="addEntry">Performs the add and any UI refresh. Runs only if the user accepts.</param>
    public static void ConfirmIfMatchesAllItems(bool matchesAllItems, Action addEntry)
    {
        if (!matchesAllItems)
        {
            addEntry();

            return;
        }

        UIManager.Add(
            new ConfirmationModal(
                TazLang.Get("agent_entry_matches_all_items_title", "Entry matches all items"),
                TazLang.Get(
                    "agent_entry_matches_all_items_warning",
                    "This entry has no graphic, hue, or regex filter, so it will match every item. Add it anyway?"
                ),
                confirmed =>
                {
                    if (confirmed)
                        addEntry();
                }
            )
        );
    }
}
