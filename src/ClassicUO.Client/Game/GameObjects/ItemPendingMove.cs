#nullable enable

using ClassicUO.Game.Managers.Structs;

namespace ClassicUO.Game.GameObjects;

/// <summary>
/// Stage of an item move sent to the server.
/// </summary>
internal enum PendingMoveStage
{
    Pickup,
    Drop,
    Equip
}

/// <summary>
/// A server item move awaiting a confirm or reject response, owned by <see cref="Item"/>.
/// </summary>
internal sealed class ItemPendingMove
{
    public ItemPendingMove(
        Item item,
        PendingMoveStage stage,
        ItemMoveSource? source,
        uint previousHeldSerial = 0
    )
    {
        Item = item;
        Stage = stage;
        Source = source;
        PreviousHeldSerial = previousHeldSerial;
    }

    public Item Item { get; }
    public uint Serial => Item.Serial;
    public ItemMoveSource? Source { get; set; }
    public PendingMoveStage Stage { get; set; }

    /// <summary>Server-held serial before this pickup was sent, restored if the pickup is rejected.</summary>
    public uint PreviousHeldSerial { get; }
}
