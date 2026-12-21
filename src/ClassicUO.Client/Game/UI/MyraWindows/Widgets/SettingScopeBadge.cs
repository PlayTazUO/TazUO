#nullable enable

using ClassicUO.Configuration;
using ClassicUO.Game.UI.MyraWindows.Theme;
using Myra.Graphics2D.UI;

namespace ClassicUO.Game.UI.MyraWindows.Widgets;

/// <summary>
/// Builds the small <c>[G]</c>, <c>[S]</c>, and <c>[A]</c> markers shown beside options backed by
/// shared settings files. Built at render time so a theme change picks up the current palette.
/// </summary>
internal static class SettingScopeBadge
{
    /// <summary>
    /// Builds the marker for <paramref name="scope"/>, or <see langword="null"/> for per-character
    /// and unannotated scopes.
    /// </summary>
    /// <param name="scope">The scope the option writes to.</param>
    /// <returns>The badge label, or <see langword="null"/> when the scope needs no marker.</returns>
    public static Widget? Create(SettingsScope? scope)
    {
        if (scope is not (SettingsScope.Global or SettingsScope.Server or SettingsScope.Account))
            return null;

        (string code, string tooltipKey) = scope.Value switch
        {
            SettingsScope.Global => ("G", "option_scope_global_tooltip"),
            SettingsScope.Server => ("S", "option_scope_server_tooltip"),
            _ => ("A", "option_scope_account_tooltip")
        };

        MyraLabel badge = MyraLabel.Hint($"[{code}]", MyraTheme.Current.Notice);
        badge.Tooltip = TazLang.Get(tooltipKey);
        return badge;
    }

    /// <summary>
    /// Places <paramref name="widget"/> and its scope badge side by side, or returns
    /// <paramref name="widget"/> untouched when the scope is not annotated.
    /// </summary>
    /// <param name="widget">The control or label to annotate.</param>
    /// <param name="scope">The scope the option writes to.</param>
    /// <returns>The annotated widget.</returns>
    public static Widget Append(Widget widget, SettingsScope? scope)
    {
        Widget? badge = Create(scope);
        if (badge == null)
            return widget;

        var row = new HorizontalStackPanel
        {
            Spacing = 4,
            VerticalAlignment = VerticalAlignment.Center
        };
        row.Widgets.Add(widget);
        row.Widgets.Add(badge);
        return row;
    }
}
