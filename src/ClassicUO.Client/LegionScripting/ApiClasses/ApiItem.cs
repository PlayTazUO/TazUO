using ClassicUO.Game;
using ClassicUO.Game.GameObjects;
using ClassicUO.Game.Managers;
using ClassicUO.Game.UI.Gumps;
using ClassicUO.LegionScripting.ApiClasses;
using ClassicUO.Utility;

namespace ClassicUO.LegionScripting.ApiClasses;

/// <summary>
/// Represents a Python-accessible item in the game world.
/// Inherits entity and positional data from <see cref="ApiEntity"/>.
/// </summary>
public class ApiItem : ApiEntity
{
    public int Amount => GetItem()?.Amount ?? 0;
    public bool IsCorpse;
    public bool Opened => GetItem()?.Opened ?? false;
    public uint Container => GetItem()?.Container ?? 0;
    public uint RootContainer => GetItem()?.RootContainer ?? 0;

    /// <summary>
    /// If this item is a corpse, the serial of the parent mobile it belongs to.
    /// </summary>
    public uint CorpseParent => GetItem()?.CorpseParent ?? 0;
    public bool OnGround => GetItem()?.OnGround ?? false;

    /// <summary>
    /// Check if this item is a container(Bag, chest, etc)
    /// </summary>
    public bool IsContainer;

    public ApiEntity RootEntity => MainThreadQueue.InvokeOnMainThread<ApiEntity>(() =>
    {
        if (item == null)
        {
            item = GetItemUnsafe();
            if (item == null) return null;
        }

        if (SerialHelper.IsMobile(item.RootContainer))
        {
            Client.Game.UO.World.Mobiles.TryGetValue(item.RootContainer, out Mobile m);

            return m != null ? new ApiMobile(m, Api) : null;
        }

        Client.Game.UO.World.Items.TryGetValue(item.RootContainer, out Item i);

        return i != null ? new ApiItem(i, Api) : null;
    });

    /// <summary>
    /// Get the items ItemData
    /// </summary>
    /// <returns></returns>
    public ApiItemData GetItemData() =>
        MainThreadQueue.InvokeOnMainThread(() =>
        {
            if (item == null)
            {
                item = GetItemUnsafe();
                if (item == null) return null;
            }

            return new ApiItemData(item.ItemData);
        });

    /// <summary>
    /// If this item matches a grid highlight rule, this is the rule name it matched against
    /// </summary>
    public string MatchingHighlightName = string.Empty;

    /// <summary>
    /// True/False if this matches a grid highlight config
    /// </summary>
    public bool MatchesHighlight;

    /// <summary>
    /// If this item is a container ( item.IsContainer ) and is open, this will return the grid container, container gump, or grid loot gump for it.
    /// </summary>
    /// <returns></returns>
    public ApiUiBaseControl GetContainerGump()
    {
        Item item = GetItem();
        if (item == null) return null;

        Gump result = MainThreadQueue.InvokeOnMainThread(() => FindContainerGump(item.Serial));

        return result != null ? new ApiUiBaseControl(result) : null;
    }

    /// <summary>
    /// Finds the open container window for <paramref name="serial"/>, skipping other gumps that share
    /// its serial. UIManager.GetGump(serial) returns the first gump of any type with that LocalSerial,
    /// and a ground item's NameOverheadGump carries the item's serial too, so it can be found instead
    /// of the container window. Must run on the main thread.
    /// </summary>
    /// <param name="serial">The container item's serial.</param>
    /// <returns>The GridContainer, ContainerGump or GridLootGump for the item, or null if none is open.</returns>
    private static Gump FindContainerGump(uint serial)
    {
        for (var node = UIManager.Gumps.Last; node != null; node = node.Previous)
        {
            if (node.Value is Gump gump && !gump.IsDisposed && gump.LocalSerial == serial &&
                (gump is GridContainer || gump is ContainerGump || gump is GridLootGump))
                return gump;
        }

        return null;
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="ApiItem"/> class from an <see cref="Item"/>.
    /// </summary>
    /// <param name="item">The item to wrap.</param>
    /// <param name="api">The script API that created the wrapper, propagated to child wrappers.</param>
    internal ApiItem(Item item, LegionAPI api = null) : base(item, api)
    {
        if (item == null) return;

        IsCorpse =  item.IsCorpse;
        MatchingHighlightName = item.HighlightName;
        MatchesHighlight = item.MatchesHighlightData;
        IsContainer = item.ItemData.IsContainer;
    }

    /// <summary>
    /// The Python-visible class name of this object.
    /// Accessible in Python as <c>obj.__class__</c>.
    /// </summary>
    public override string __class__ => "ApiItem";

    protected Item item;
    protected Item GetItemUnsafe()
        => ResolveCached(ref item, Serial, static s => Client.Game.UO.World.Items.TryGetValue(s, out Item i) ? i : null);

    protected Item GetItem()
    {
        if (item != null && !item.IsDestroyed && item.Serial == Serial) return item;

        return MainThreadQueue.InvokeOnMainThread(GetItemUnsafe);
    }

    /// <summary>
    /// Gets the item name and properties (tooltip text).
    /// This returns the name and properties in a single string. You can split it by newline if you want to separate them.
    /// </summary>
    /// <param name="wait">True or false to wait for name and props</param>
    /// <param name="timeout">Timeout in seconds</param>
    /// <returns>Item name and properties, or empty string if we don't have them.</returns>
    public string NameAndProps(bool wait = false, int timeout = 10) => GetNameAndProps(wait, timeout);
}
