using ClassicUO.Game;
using ClassicUO.Game.Data;
using ClassicUO.Game.GameObjects;
using ClassicUO.Game.Managers;
using ClassicUO.Game.Map;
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
        if (serial != world.Player)
            return;

        PlayerMobile player = world.Player;
        WalkerManager walker = player.Walker;

        bool samePosition = player.X == x && player.Y == y && player.Z == z;
        bool placementCurrent = samePosition && IsPlayerInWorldTile(player);
        ushort fixedHue = Entity.GetFixedHue(hue);
        bool redundantUpdate =
            placementCurrent
            && player.OriginalGraphic == graphic
            && player.Flags == flags
            && (player.Direction & Direction.Mask) == (direction & Direction.Mask)
            && (player.OriginalHue.HasValue ? player.OriginalHue.Value == fixedHue : player.Hue == fixedHue)
            && world.RangeSize.X == x
            && world.RangeSize.Y == y
            && player.Steps.Count == 0
            && walker.StepsCount == 0
            && walker.UnacceptedPacketsCount == 0
            && !walker.WalkingFailed
            && !walker.ResendPacketResync;

        world.RangeSize.X = x;
        world.RangeSize.Y = y;

        bool olddead = player.IsDead;

        bool preserveQueue =
            preserveStepQueue
            && !walker.WalkingFailed
            && !walker.ResendPacketResync;

        player.CloseBank();
        walker.WalkingFailed = false;
        player.Graphic = graphic;
        player.Direction = direction & Direction.Mask;
        player.FixHue(hue);
        player.Flags = flags;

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

        if (olddead != player.IsDead)
        {
            if (player.IsDead)
                world.ChangeSeason(Game.Managers.Season.Desolation, 42);
            else
                world.ChangeSeason(world.OldSeason, world.OldMusicIndex);
        }

        walker.ResendPacketResync = false;

        if (!placementCurrent || preserveQueue)
        {
            player.CloseRangedGumps();
        }

        if (!preserveQueue && !placementCurrent)
        {
            player.SetInWorldTile(x, y, z);
        }

        if (!redundantUpdate)
        {
            player.UpdateAbilities();
        }
    }

    private static bool IsPlayerInWorldTile(PlayerMobile player)
    {
        Map map = player.World.Map;

        if (map == null)
            return false;

        Chunk chunk = map.GetChunk(player.X, player.Y, false);

        if (chunk == null)
            return false;

        int tileX = player.X % 8;
        int tileY = player.Y % 8;

        for (GameObject obj = chunk.GetHeadObject(tileX, tileY); obj != null; obj = obj.TNext)
        {
            if (ReferenceEquals(obj, player))
                return true;
        }

        return false;
    }
}
