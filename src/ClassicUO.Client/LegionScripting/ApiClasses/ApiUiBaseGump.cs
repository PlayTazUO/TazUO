using ClassicUO.Game.Managers;
using ClassicUO.Game.UI.Controls;
using ClassicUO.Game.UI.Gumps;

namespace ClassicUO.LegionScripting.ApiClasses;

/// <summary>
/// Python API wrapper for Gump (game window) objects in TazUO.
/// Provides safe, thread-marshaled access to gump properties and methods from Python scripts.
/// Inherits all control manipulation methods from ApiUiBaseControl.
/// Used in python API
/// </summary>
public class ApiUiBaseGump(Gump gump) : ApiUiBaseControl(gump), IApiGump
{
    /// <summary>
    /// Gets whether the gump has been disposed and is no longer valid.
    /// Returns true if the gump is disposed or no longer exists.
    /// Used in python API
    /// </summary>
    public new bool IsDisposed => GetProp(() => Gump.IsDisposed, true);

    /// <summary>
    /// Gets the original packet text that was used to create this gump.
    /// This contains the gump layout and content data sent from the server.
    /// Used in python API
    /// </summary>
    public string PacketGumpText => GetProp(() => Gump.PacketGumpText, string.Empty);

    /// <summary>
    /// Gets the runtime type name of the underlying gump, e.g. "WorldMapGump".
    /// Used in python API
    /// </summary>
    /// <returns>The gump's runtime type name</returns>
    public string GetGumpType() => GetProp(() => Gump.GetType().Name, string.Empty);

    /// <summary>
    /// Gets or Sets the ability to close the gump with a right click
    /// </summary>
    public bool CanCloseWithRightClick
    {
        get => GetProp(() => Gump.CanCloseWithRightClick);
        set => SetProp(() => Gump.CanCloseWithRightClick = value);
    }

    public UILayer LayerOrder
    {
        get => GetProp(() => Gump.LayerOrder, UILayer.Default);
        set => SetProp(() => Gump.LayerOrder = value);
    }

    /// <summary>
    /// Gets the underlying Gump instance that this wrapper represents.
    /// Used internally by the scripting system to access the actual game object.
    /// </summary>
    public Gump Gump { get; } = gump;

    /// <summary>
    /// Ensures the gump is fully visible within the screen boundaries.
    /// Adjusts the gump's position if it extends beyond the screen edges.
    /// Used in python API
    /// </summary>
    public void SetInScreen() => SetProp(Gump.SetInScreen);

    /// <summary>
    /// Centers the gump vertically within the entire screen.
    /// This accounts for the full screen dimensions, including all UI elements.
    /// Used in python API
    /// </summary>
    public void CenterYInScreen() => SetProp(Gump.CenterYInScreen);

    /// <summary>
    /// Centers the gump horizontally within the entire screen.
    /// This accounts for the full screen dimensions, including all UI elements.
    /// Used in python API
    /// </summary>
    public void CenterXInScreen() => SetProp(Gump.CenterXInScreen);
}
