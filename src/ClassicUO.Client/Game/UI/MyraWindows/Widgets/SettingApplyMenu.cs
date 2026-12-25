#nullable enable

using System;
using System.Reflection;
using ClassicUO.Configuration;
using ClassicUO.Input;
using Myra.Graphics2D.UI;

namespace ClassicUO.Game.UI.MyraWindows.Widgets;

/// <summary>
/// Adds the small per-option "Apply to..." menu that copies one profile-backed value into other
/// character profiles through <see cref="SettingPropagator"/>.
/// </summary>
internal static class SettingApplyMenu
{
    private const string MENU_BUTTON_LABEL = "...";

    /// <summary>
    /// Appends the apply menu beside <paramref name="widget"/> when <paramref name="member"/> resolves to
    /// a serialized <see cref="Profile"/> property. Other widgets are returned untouched.
    /// </summary>
    /// <param name="widget">The option's own control.</param>
    /// <param name="member">The bound profile member, or null for custom/unscoped options.</param>
    /// <param name="getValue">Reads the accessor's value when a target is chosen.</param>
    /// <returns>The original widget or a row containing it and its apply menu.</returns>
    public static Widget Append(Widget widget, MemberInfo? member, Func<object?>? getValue)
    {
        if (widget == null || member == null || getValue == null)
            return widget!;

        ProfileSetting? setting = ProfileSetting.TryCreate(member);

        if (setting == null)
            return widget;

        var button = new MyraButton(MENU_BUTTON_LABEL, style: MyraLabel.TextStyle.P)
        {
            Tooltip = TazLang.Get("options_apply_scope_button_tooltip")
        };
        button.OnClick = () => ShowMenu(button, setting, getValue);

        var row = new HorizontalStackPanel
        {
            Spacing = 2,
            VerticalAlignment = VerticalAlignment.Center
        };
        row.Widgets.Add(widget);
        row.Widgets.Add(button);
        return row;
    }

    private static void ShowMenu(Widget anchor, ProfileSetting setting, Func<object?> getValue)
    {
        var menu = new VerticalMenu();
        AddItem(menu, "options_apply_scope_account", ProfileApplyTarget.Account, setting, getValue);
        AddItem(menu, "options_apply_scope_server", ProfileApplyTarget.Server, setting, getValue);
        AddItem(menu, "options_apply_scope_all", ProfileApplyTarget.All, setting, getValue);
        AddItem(menu, "options_apply_scope_default", ProfileApplyTarget.Default, setting, getValue);
        anchor.Desktop?.ShowContextMenu(menu, Mouse.Position);
    }

    private static void AddItem(
        VerticalMenu menu,
        string localizationKey,
        ProfileApplyTarget target,
        ProfileSetting setting,
        Func<object?> getValue
    )
    {
        var item = new MenuItem { Text = TazLang.Get(localizationKey) };
        item.Selected += (_, _) => SettingPropagator.ApplyAndReport(setting, getValue(), target);
        menu.Items.Add(item);
    }
}
