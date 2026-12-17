#nullable enable
using System;
using System.Collections.Generic;
using ClassicUO.Configuration;
using Myra.Graphics2D.UI;

namespace ClassicUO.Game.UI.MyraWindows.Widgets;

/// <summary>
/// Edits a collection constant one element at a time. Works on a copy, so dismissing the dialog
/// leaves the entry untouched.
/// </summary>
/// <remarks>
/// Elements show their text without the quoting that wraps them, and a new element inherits the
/// delimiters of the one before it - so adding to a list of strings produces another string.
/// </remarks>
internal static class ScriptConstantElementsDialog
{
    private const int ELEMENT_BOX_MIN_WIDTH = 180;
    private const int ELEMENTS_MAX_HEIGHT = 300;

    /// <summary>Opens the dialog for one constant</summary>
    /// <param name="entry">Entry whose elements to edit</param>
    /// <param name="onChanged">Raised once accepted, so the window can track unsaved state</param>
    /// <param name="onValueReplaced">Raised once accepted, so the row can be rebuilt</param>
    public static void Show(ScriptConstantEdit entry, Action onChanged, Action onValueReplaced)
    {
        List<ScriptConstantElementEdit> elements = [..entry.Elements];
        var elementsPanel = new VerticalStackPanel { Spacing = 2 };

        void Rebuild()
        {
            elementsPanel.Widgets.Clear();

            for (int index = 0; index < elements.Count; index++)
                elementsPanel.Widgets.Add(BuildElementRow(elements, index, Rebuild));

            elementsPanel.Widgets.Add(new MyraButton(TazLang.Get("script_constants_add_element"), () =>
            {
                elements.Add(NextElement(elements));
                Rebuild();
            })
            {
                Tooltip = TazLang.Get("script_constants_add_element_tooltip"),
            });
        }

        Rebuild();

        var content = new VerticalStackPanel { Spacing = 4 };
        content.Widgets.Add(new ScrollViewer { MaxHeight = ELEMENTS_MAX_HEIGHT, Content = elementsPanel });

        string title = TazLang.GetEx("script_constants_elements_title", "Elements: {0}", [entry.Constant.Name]);

        // Registers itself with the UIManager, so nothing here has to hold it.
        _ = new MyraDialog(title, content, accepted =>
        {
            if (!accepted)
                return;

            entry.CommitElements(elements);
            onChanged();
            onValueReplaced();
        });
    }

    /// <summary>Builds one element's row: its index, an editable value, and a remove button</summary>
    /// <param name="elements">The list being edited; written in place</param>
    /// <param name="index">Which element this row edits</param>
    /// <param name="rebuild">Re-runs the whole list, so removal can renumber the rows after it</param>
    /// <returns>The row</returns>
    private static HorizontalStackPanel BuildElementRow(List<ScriptConstantElementEdit> elements, int index, Action rebuild)
    {
        var row = new HorizontalStackPanel { Spacing = 4 };
        row.Widgets.Add(new MyraLabel($"[{index}]", MyraLabel.TextStyle.P));

        var box = new MyraInputBox { Text = elements[index].Text, MinWidth = ELEMENT_BOX_MIN_WIDTH };
        box.TextChangedByUser += (_, _) => elements[index] = elements[index] with { Text = box.Text ?? string.Empty };
        row.Widgets.Add(box);

        row.Widgets.Add(new DangerButton("X", () =>
        {
            elements.RemoveAt(index);
            rebuild();
        })
        {
            Tooltip = TazLang.Get("script_constants_remove_element"),
        });

        return row;
    }

    /// <summary>A blank element shaped like the last one, so a list of strings stays a list of strings</summary>
    /// <param name="elements">The list being added to</param>
    /// <returns>The new element</returns>
    private static ScriptConstantElementEdit NextElement(List<ScriptConstantElementEdit> elements) =>
        elements.Count == 0
            ? new ScriptConstantElementEdit(string.Empty, "0", string.Empty)
            : new ScriptConstantElementEdit(elements[^1].Prefix, string.Empty, elements[^1].Suffix);
}
