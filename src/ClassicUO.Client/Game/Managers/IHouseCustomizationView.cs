#nullable enable

using System;

namespace ClassicUO.Game.Managers;

/// <summary>
/// A window that edits the active <see cref="HouseCustomizationManager"/>.
/// </summary>
/// <remarks>
/// Only one view is attached to the manager at a time. The manager calls <see cref="RefreshView"/>
/// when the house or tool state changes outside that window, so the view must rebuild from the
/// manager instead of keeping its own copy of the state.
/// <para>
/// Deliberately not extending <c>IGui</c>: listing an interface derived from it on
/// <c>HouseCustomizationGump</c> re-maps <c>IGui.Update()</c> to that gump's hiding <c>Update()</c>
/// instead of the base <c>Gump.Update()</c>, which leaves the gump unsized and untargetable.
/// </para>
/// </remarks>
public interface IHouseCustomizationView : IDisposable
{
    /// <summary>The selected style/item index used when building from the world.</summary>
    int Page { get; set; }

    /// <summary>Redraws the window from the manager's current state.</summary>
    void RefreshView();

    /// <summary>Recomputes the paging list size; scroll-based views ignore it.</summary>
    void UpdateMaxPage();
}
