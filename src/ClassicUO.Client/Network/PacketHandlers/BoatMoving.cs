using ClassicUO.Configuration;
using ClassicUO.Game;
using ClassicUO.Game.Data;
using ClassicUO.Game.GameObjects;
using ClassicUO.IO;
using ClassicUO.Network.PacketHandlers.Helpers;
using Microsoft.Xna.Framework;

namespace ClassicUO.Network.PacketHandlers;

internal static class BoatMoving
{
    public static void Receive(World world, ref StackDataReader p)
    {
        if (!world.InGame)
            return;

        uint serial = p.ReadUInt32BE();
        byte boatSpeed = p.ReadUInt8();
        Direction movingDirection = (Direction)p.ReadUInt8() & Direction.Mask;
        Direction facingDirection = (Direction)p.ReadUInt8() & Direction.Mask;
        ushort x = p.ReadUInt16BE();
        ushort y = p.ReadUInt16BE();
        ushort z = p.ReadUInt16BE();

        Item multi = world.Items.Get(serial);

        if (multi == null)
            return;

        bool smooth =
            ProfileManager.CurrentProfile != null
            && ProfileManager.CurrentProfile.UseSmoothBoatMovement;

        int deltaX = 0;
        int deltaY = 0;
        int deltaZ = 0;

        if (smooth)
        {
            world.BoatMovingManager.AddStep(
                serial,
                boatSpeed,
                movingDirection,
                facingDirection,
                x,
                y,
                (sbyte)z
            );
            world.BoatMovingManager.BeginEntityUpdate(serial);
        }
        else
        {
            deltaX = x - multi.X;
            deltaY = y - multi.Y;
            deltaZ = (sbyte)z - multi.Z;

            multi.SetInWorldTile(x, y, (sbyte)z);

            if (world.HouseManager.TryGetHouse(serial, out House house))
                house.Generate(true, true, true);
        }

        int count = p.ReadUInt16BE();

        for (int i = 0; i < count; i++)
        {
            uint cSerial = p.ReadUInt32BE();
            ushort cx = p.ReadUInt16BE();
            ushort cy = p.ReadUInt16BE();
            ushort cz = p.ReadUInt16BE();

            if (cSerial == world.Player)
            {
                world.RangeSize.X = cx;
                world.RangeSize.Y = cy;
            }

            Entity ent = world.Get(cSerial);

            if (smooth)
            {
                // Track unknown serials too: the mobile may be created before the next boat packet
                // and still needs the deck offset to land on the right spot.
                world.BoatMovingManager.PushItemToList(
                    serial,
                    cSerial,
                    x - cx,
                    y - cy,
                    (sbyte)(z - cz)
                );
            }

            if (ent == null)
                continue;

            if (smooth)
                continue;

            UpdateEntity(world, ent, cSerial, cx, cy, (sbyte)cz, deltaX, deltaY, deltaZ);
        }

        if (smooth)
            world.BoatMovingManager.EndEntityUpdate(serial);
    }

    private static void UpdateEntity(
        World world,
        Entity ent,
        uint cSerial,
        ushort cx,
        ushort cy,
        sbyte cz,
        int deltaX,
        int deltaY,
        int deltaZ
    )
    {
        if (ent is Mobile mobile && mobile.WalkedRecently)
        {
            mobile.MoveWithBoat(deltaX, deltaY, deltaZ);

            if (cSerial == world.Player)
            {
                PlayerHelpers.UpdatePlayer(
                    world,
                    cSerial,
                    ent.Graphic,
                    0,
                    ent.Hue,
                    ent.Flags,
                    cx,
                    cy,
                    cz,
                    0,
                    world.Player.Direction,
                    preserveStepQueue: true
                );
            }
            else if (NeedsPositionSync(mobile, cx, cy, cz))
            {
                UpdateGameObject(world, ent, cSerial, cx, cy, cz);
            }

            return;
        }

        if (cSerial == world.Player)
        {
            PlayerHelpers.UpdatePlayer(
                world,
                cSerial,
                ent.Graphic,
                0,
                ent.Hue,
                ent.Flags,
                cx,
                cy,
                cz,
                0,
                world.Player.Direction
            );
        }
        else if (ent is Mobile standing)
        {
            standing.SetBoatOffset(Vector3.Zero);
            standing.SetInWorldTile(cx, cy, cz);
        }
        else
        {
            UpdateGameObject(world, ent, cSerial, cx, cy, cz);
        }
    }

    private static bool NeedsPositionSync(Mobile mobile, ushort x, ushort y, sbyte z)
    {
        mobile.GetEndPosition(out int endX, out int endY, out sbyte endZ, out _);
        return endX != x || endY != y || endZ != z;
    }

    private static void UpdateGameObject(World world, Entity ent, uint cSerial, ushort cx, ushort cy, sbyte cz)
    {
        ObjectHelpers.UpdateGameObject(
            world,
            cSerial,
            ent.Graphic,
            0,
            (ushort)(ent.Graphic == 0x2006 ? ((Item)ent).Amount : 0),
            cx,
            cy,
            cz,
            SerialHelper.IsMobile(ent) ? ent.Direction : 0,
            ent.Hue,
            ent.Flags,
            0,
            0,
            1
        );
    }
}
