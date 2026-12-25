using ClassicUO.Game;
using ClassicUO.Game.Data;
using ClassicUO.Game.Managers;
using ClassicUO.Game.Scenes;

namespace ClassicUO.Network.PacketHandlers.Helpers;

internal static class PlayerHelpers
{
    /// <summary>
    /// Applies a server player update. When <paramref name="preserveStepQueue" /> is true, pending
    /// movement is left alone so a boat step can translate it without cancelling the walk, unless
    /// the walker needs recovery from a failed or unconfirmed walk.
    /// </summary>
    /// <param name="preserveStepQueue">
    /// Preserve pending movement unless the walker needs recovery from a failed or unconfirmed walk.
    /// </param>
    public static void UpdatePlayer(
        World world,
        uint serial,
        ushort graphic,
        byte graph_inc,
        ushort hue,
        Flags flags,
        ushort x,
        ushort y,
        sbyte z,
        ushort serverID,
        Direction direction,
        bool preserveStepQueue = false
    )
    {
        if (serial == world.Player)
        {
            world.RangeSize.X = x;
            world.RangeSize.Y = y;

            bool olddead = world.Player.IsDead;
            ushort old_graphic = world.Player.Graphic;

            WalkerManager walker = world.Player.Walker;

            bool preserveQueue =
                preserveStepQueue
                && !walker.WalkingFailed
                && !walker.ResendPacketResync;

            world.Player.CloseBank();
            walker.WalkingFailed = false;
            world.Player.Graphic = graphic;
            world.Player.Direction = direction & Direction.Mask;
            world.Player.FixHue(hue);
            world.Player.Flags = flags;

            if (!preserveQueue)
            {
                world.BoatMovingManager.DetachIfMoved(serial, x, y, z);
                walker.DenyWalk(0xFF, -1, -1, -1);
            }

            GameScene gs = Client.Game.GetScene<GameScene>();

            if (gs != null)
            {
                world.Weather.Reset();
                gs.UpdateDrawPosition = true;
            }

            // std client keeps the target open!
            /*if (old_graphic != 0 && old_graphic != world.Player.Graphic)
            {
                if (world.Player.IsDead)
                {
                    TargetManager.Reset();
                }
            }*/

            if (olddead != world.Player.IsDead)
            {
                if (world.Player.IsDead)
                    world.ChangeSeason(Game.Managers.Season.Desolation, 42);
                else
                    world.ChangeSeason(world.OldSeason, world.OldMusicIndex);
            }

            walker.ResendPacketResync = false;
            world.Player.CloseRangedGumps();

            if (!preserveQueue)
            {
                world.Player.SetInWorldTile(x, y, z);
            }

            world.Player.UpdateAbilities();
        }
    }
}
