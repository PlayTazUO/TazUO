using System.Collections.Generic;
using ClassicUO.Game.GameObjects;

namespace ClassicUO.Game.Managers
{
    internal static class ForcedTooltipManager
    {
        //This class is intended to help generate tooltips for servers before tooltips existed.

        private static readonly Dictionary<uint, long> _requestedSingleClick = new();
        private const long DELAY = 500;
        private const uint UPDATE_DELAY = 1500;
        public static void RequestName(World world, uint serial) =>
            RequestName(world, serial, world.OPL.GetProperty(serial));

        public static void RequestName(World world, Entity entity) =>
            RequestName(world, entity.Serial, entity.OPL);

        private static void RequestName(World world, uint serial, ItemProperty property)
        {
            if (world.ClientFeatures.TooltipsEnabled) return;

            if (_requestedSingleClick.TryGetValue(serial, out long timeRequested))
                if (Time.Ticks < timeRequested)
                    return;

            if (property != null && property.Revision > Time.Ticks) return;

            _requestedSingleClick[serial] = Time.Ticks + DELAY;
            GameActions.SingleClick(world, serial);
        }

        public static bool IsObjectTextRequested(World world, Entity parent, string text, ushort hue)
        {
            if (parent == null || world.ClientFeatures.TooltipsEnabled) return false;

            if (!_requestedSingleClick.ContainsKey(parent.Serial)) return false;

            if (Time.Ticks > _requestedSingleClick[parent.Serial])
            {
                _requestedSingleClick.Remove(parent.Serial);
                return false;
            }

            ItemProperty property = parent.OPL;

            if (property != null && property.Revision >= Time.Ticks)
            {
                string name = property.Name;
                string data = property.Data;

                if (!string.IsNullOrEmpty(name) && name != text) //Item has a name, but it doesn't match what was sent. This could be another line of data.
                {

                    if ((!string.IsNullOrEmpty(data) && data.IndexOf(text) < 0) || string.IsNullOrEmpty(data)) //Annoying IndexOf returns 0 is string is string.Empty
                    {
                        world.OPL.Add(parent.Serial, Time.Ticks + UPDATE_DELAY, name, data + "\n" + text, 0);
                    }
                }
                else if (string.IsNullOrEmpty(name)) //Name is empty
                {
                    world.OPL.Add(parent.Serial, Time.Ticks + UPDATE_DELAY, text, string.Empty, 0);
                }
            }
            else
            {
                world.OPL.Add(parent.Serial, Time.Ticks + UPDATE_DELAY, text, string.Empty, 0);
            }
            return true;
        }
    }
}
