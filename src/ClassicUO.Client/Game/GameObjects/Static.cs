// SPDX-License-Identifier: BSD-2-Clause

using ClassicUO.Game.Data;
using ClassicUO.Game.Managers;
using ClassicUO.Assets;
using ClassicUO.Utility;
using System.Runtime.CompilerServices;

namespace ClassicUO.Game.GameObjects
{
    public sealed partial class Static : GameObject
    {
        //private static readonly QueuedPool<Static> _pool = new QueuedPool<Static>
        //(
        //    Constants.PREDICTABLE_STATICS,
        //    s =>
        //    {
        //        s.IsDestroyed = false;
        //        s.AlphaHue = 0;
        //        s.FoliageIndex = 0;
        //    }
        //);

        public Static(World world) : base(world) { }

        public string Name => ItemData.Name;

        public new ushort OriginalGraphic { get; private set; }

        public ref StaticTiles ItemData
        {
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            get => ref Client.Game.UO.FileManager.TileData.GetStaticTile(Graphic);
        }

        public bool IsVegetation;
        public int Index;

        private bool _isLight;


        public static Static Create(World world, ushort graphic, ushort hue, int index)
        {
            var s = new Static(world); // _pool.GetOne();
            s.Graphic = s.OriginalGraphic = graphic;
            s.Hue = hue;
            s.UpdateGraphicBySeason();
            s.Index = index;

            if (s.ItemData.Height > 5 || s.ItemData.Height == 0)
            {
                s._canBeTransparent = 1;
            }
            else if (s.ItemData.IsRoof || s.ItemData.IsSurface && s.ItemData.IsBackground || s.ItemData.IsWall)
            {
                s._canBeTransparent = 1;
            }
            else if (s.ItemData.Height == 5 && s.ItemData.IsSurface && !s.ItemData.IsBackground)
            {
                s._canBeTransparent = 1;
            }
            else
            {
                s._canBeTransparent = 0;
            }

            s._isLight = s.ItemData.IsLight;

            return s;
        }

        public void SetGraphic(ushort g) => Graphic = g;

        public void RestoreOriginalGraphic() => Graphic = OriginalGraphic;

        public override void UpdateGraphicBySeason()
        {
            SetGraphic(SeasonManager.GetSeasonGraphic(World.Season, OriginalGraphic, World.ClientFeatures.SeasonalGraphics));
            AllowedToDraw = CanBeDrawn(World, Graphic);
            IsVegetation = StaticFilters.IsVegetation(OriginalGraphic) || StaticFilters.IsVegetation(Graphic);
        }

        public override void Destroy()
        {
            if (IsDestroyed)
            {
                return;
            }

            base.Destroy();
            //_pool.ReturnOne(this);
        }
    }
}
