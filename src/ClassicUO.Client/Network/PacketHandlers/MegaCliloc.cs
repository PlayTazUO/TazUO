using System;
using ClassicUO.Assets;
using ClassicUO.Game;
using ClassicUO.Game.Data;
using ClassicUO.Game.GameObjects;
using ClassicUO.Game.Managers;
using ClassicUO.Game.UI.Gumps;
using ClassicUO.IO;
using ClassicUO.Utility.Logging;

namespace ClassicUO.Network.PacketHandlers;

internal static class MegaCliLoc
{
    /// <summary>
    /// Takes in a property list and processes it on <see cref="BackgroundWorkerQueue"/>; <see cref="World.OPL"/>
    /// and the UI are updated on the main thread afterwards, so not yet when this returns.
    /// </summary>
    /// <param name="world">The world the list belongs to</param>
    /// <param name="p">The packet, positioned past its header</param>
    public static void Receive(World world, ref StackDataReader p)
    {
        if (!world.InGame)
            return;

        ushort unknown = p.ReadUInt16BE();

        if (unknown > 1)
            return;

        uint serial = p.ReadUInt32BE();

        p.Skip(2);

        uint revision = p.ReadUInt32BE();

        // The reader's buffer is reused for the next packet, so the worker needs its own copy
        byte[] entries = p.Remaining > 0 ? p.Buffer.Slice(p.Position, p.Remaining).ToArray() : [];
        var request = new OplRequest(entries, Client.Game.UO.Version, world.Player.Strength);
        ClilocLoader clilocs = Client.Game.UO.FileManager.Clilocs;
        int updateID = world.OPL.BeginUpdate(serial, revision);

        BackgroundWorkerQueue.EnqueueAction(() =>
        {
            OplResult result = null;

            try
            {
                result = OplProcessor.Process(request, clilocs.Translate);
            }
            catch (Exception e)
            {
                Log.Error($"Failed to process the property list of 0x{serial:X8}: {e}");
            }

            // The tooltip cache is optional; failing to build it must not discard the decoded list
            ItemPropertiesData properties = result != null
                ? ItemPropertiesData.TryCreate(result.Name, result.Data)
                : null;

            // Also on failure, or the object would count as pending forever and never be requested again
            MainThreadQueue.EnqueueAction(() =>
            {
                if (world.OPL.TryCompleteUpdate(serial, updateID) && result != null)
                    Apply(world, serial, revision, result, properties);
            });
        });
    }

    private static void Apply(World world, uint serial, uint revision, OplResult result, ItemPropertiesData properties)
    {
        Entity entity = world.Mobiles.Get(serial);

        if (entity == null)
        {
            if (SerialHelper.IsMobile(serial))
                Log.Warn("Searching a mobile into World.Items from MegaCliloc packet");

            entity = world.Items.Get(serial);
        }

        int nameCliloc = 0;

        if (result.Clilocs != null && entity != null && !SerialHelper.IsMobile(serial))
        {
            entity.Name = result.Name;
            nameCliloc = result.NameCliloc;
        }

        world.OPL.Add(serial, revision, result.Name, result.Data, nameCliloc, result.Clilocs, result.Weight, properties);

        UIManager.GetGump<SpellbookGump>(serial)?.RequestUpdateContents();

        if (entity is Item item)
            UpdateShopGumps(world, item, result.Name);
    }

    private static void UpdateShopGumps(World world, Item item, string name)
    {
        Item container = SerialHelper.IsValid(item.Container) ? world.Items.Get(item.Container) : null;

        if (container?.Layer is not (Layer.ShopBuy or Layer.ShopBuyRestock or Layer.ShopSell))
            return;

        if (!SerialHelper.IsValid(container.Serial))
            return;

        UIManager.GetGump<ShopGump>(container.RootContainer)?.SetNameTo(item, name);
        UIManager.GetGump<ModernShopGump>(container.RootContainer)?.SetNameTo(item, name);
    }
}
