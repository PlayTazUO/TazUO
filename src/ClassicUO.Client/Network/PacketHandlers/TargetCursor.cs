using ClassicUO.Game;
using ClassicUO.Game.Managers;
using ClassicUO.Game.Managers.SpellVisualRange;
using ClassicUO.IO;

namespace ClassicUO.Network.PacketHandlers;

internal static class TargetCursor
{
    public static void Receive(World world, ref StackDataReader p)
    {
        var cursorTarget = (CursorTarget)p.ReadUInt8();
        uint cursorId = p.ReadUInt32BE();
        var targetType = (TargetType)p.ReadUInt8();

        world.TargetManager.SetTargeting(cursorTarget, cursorId, targetType, fromServer: true);

        if (world.TargetManager.IsTargeting)
            SpellVisualRangeManager.Instance.OnServerTargetCursorReceived();

        if (world.Party.PartyHealTimer < Time.Ticks && world.Party.PartyHealTarget != 0)
        {
            world.TargetManager.Target(world.Party.PartyHealTarget);
            world.Party.PartyHealTimer = 0;
            world.Party.PartyHealTarget = 0;
        }
        else if (TargetManager.NextAutoTarget.IsSet && TargetManager.NextAutoTarget.Matches(targetType))
        {
            AutoTargetInfo autoTarget = TargetManager.NextAutoTarget;

            if (autoTarget.IsPosition)
            {
                ushort graphic = autoTarget.Graphic;
                ushort x = autoTarget.X;
                ushort y = autoTarget.Y;
                sbyte z = autoTarget.Z;
                world.TargetManager.Target(graphic, x, y, z);
            }
            else
                world.TargetManager.Target(autoTarget.TargetSerial);
        }

        // Always clear after any target cursor (no queuing)
        TargetManager.NextAutoTarget.Clear();
    }
}
