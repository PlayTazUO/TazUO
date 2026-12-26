// SPDX-License-Identifier: BSD-2-Clause

using System;
using System.Runtime.CompilerServices;
using ClassicUO.Game.Data;
using ClassicUO.Game.Managers;
using ClassicUO.Game.UI.Gumps;
using ClassicUO.Network;
using ClassicUO.Renderer;
using ClassicUO.Utility;
using static ClassicUO.Network.AsyncNetClient;

namespace ClassicUO.Game.GameObjects
{
    public enum HitsRequestStatus
    {
        None,
        Pending,
        Received
    }

    public abstract class Entity : GameObject, IEquatable<Entity>
    {
        private static readonly RenderedText[] _hitsPercText = new RenderedText[101];
        private Direction _direction;


        protected Entity(World world, uint serial) : base(world)
        {
            Serial = serial;
        }

        public byte AnimIndex;
        public bool ExecuteAnimation = true;
        internal long LastAnimationChangeTime;
        public Flags Flags;
        public ushort Hits { get => hits; set
            {
                if(Serial == World.Player)
                {
                    hits = value;
                    EventSink.InvokeOnPlayerStatChange(this, value);
                }
                else
                {
                    hits = value;
                }

                NextHitsUpdate = Time.Ticks + Constants.RECHECK_HITS_STATUS;
            }
        }
        public ushort HitsMax;
        public byte HitsPercentage;
        public bool IsClicked;
        public uint LastStepTime;
        public ItemProperty OPL;
        public string Name { get
            {
                return field;
            }
            set
            {
                field = value;
                NameUpdated();
            } 
        }
        public uint Serial;
        public HitsRequestStatus HitsRequest;
        public uint NextHitsUpdate;
        private ushort hits;

        public bool IsHidden => (Flags & Flags.Hidden) != 0;

        public Direction Direction
        {
            get => _direction;
            set
            {
                if (_direction != value)
                {
                    _direction = value;
                    OnDirectionChanged();
                }
            }
        }

        public bool Exists => World.Contains(Serial);

        public RenderedText HitsTexture => _hitsPercText[HitsPercentage % _hitsPercText.Length];

        public virtual void NameUpdated() {}
        public virtual void OPLUpdated(ItemProperty newProps) {}

        public bool Equals(Entity e) => e != null && Serial == e.Serial;

        public void FixHue(ushort hue)
        {
            ushort fixedColor = GetFixedHue(hue);

            // Don't clobber an active script highlight; refresh its restore baseline instead.
            if (OriginalHue.HasValue)
            {
                OriginalHue = fixedColor;
                return;
            }

            Hue = fixedColor;
        }

        /// <summary>
        /// Normalizes a wire hue the same way <see cref="FixHue"/> stores it, without mutating the entity.
        /// </summary>
        /// <param name="hue">Hue value from a packet.</param>
        /// <returns>The normalized hue.</returns>
        internal static ushort GetFixedHue(ushort hue)
        {
            ushort fixedColor = (ushort)(hue & 0x3FFF);

            if (fixedColor != 0)
            {
                if (fixedColor > Client.Game.UO.FileManager.Hues.HuesCount)
                {
                    fixedColor = 1;
                }

                fixedColor |= (ushort)(hue & 0xC000);
            }
            else
            {
                fixedColor = (ushort)(hue & 0x8000);
            }

            return fixedColor;
        }

        public void UpdateHits(byte perc)
        {
            if (perc != HitsPercentage)
            {
                HitsPercentage = perc;

                ref RenderedText rtext = ref _hitsPercText[perc % _hitsPercText.Length];

                if (rtext == null || rtext.IsDestroyed)
                {
                    ushort color = 0x0044;

                    if (perc < 30)
                    {
                        color = 0x0021;
                    }
                    else if (perc < 50)
                    {
                        color = 0x0030;
                    }
                    else if (perc < 80)
                    {
                        color = 0x0058;
                    }

                    rtext = RenderedText.Create($"[{perc}%]", color, 3, false);
                }
            }
        }

        public virtual void CheckGraphicChange(byte animIndex = 0)
        {
        }

        public override void Update()
        {
            base.Update();

            if (ObjectHandlesStatus == ObjectHandlesStatus.OPEN)
            {
                ObjectHandlesStatus = ObjectHandlesStatus.DISPLAYING;

                // TODO: Some servers may not want to receive this (causing original client to not send it),
                //but all servers tested (latest POL, old POL, ServUO, Outlands) do.
                if ( /*Client.Game.UO.Version > ClientVersion.CV_200 &&*/ SerialHelper.IsMobile(Serial))
                {
                    Socket.Send_NameRequest(Serial);
                }

                UIManager.Add(new NameOverheadGump(World, this), false);
            }


            if (HitsMax > 0)
            {
                int perc = MathHelper.PercentageOf(Hits, HitsMax);
                perc = perc > 100 ? 100 : perc < 0 ? 0 : perc;

                UpdateHits((byte)perc);
            }
        }

        public override void Destroy()
        {
            base.Destroy();

            GameActions.SendCloseStatus(World, Serial, HitsRequest >= HitsRequestStatus.Pending);

            AnimIndex = 0;
            LastAnimationChangeTime = 0;

            if (OPL?.Parsed != null)
                OPL.Parsed.item = null;

            OPL = null;
        }

        public Item FindItem(ushort graphic, ushort hue = 0xFFFF)
        {
            Item item = null;

            if (hue == 0xFFFF)
            {
                int minColor = 0xFFFF;

                for (LinkedObject i = Items; i != null; i = i.Next)
                {
                    var it = (Item) i;

                    if (it.Graphic == graphic)
                    {
                        if (it.Hue < minColor)
                        {
                            item = it;
                            minColor = it.Hue;
                        }
                    }

                    if (SerialHelper.IsValid(it.Container))
                    {
                        Item found = it.FindItem(graphic, hue);

                        if (found != null && found.Hue < minColor)
                        {
                            item = found;
                            minColor = found.Hue;
                        }
                    }
                }
            }
            else
            {
                for (LinkedObject i = Items; i != null; i = i.Next)
                {
                    var it = (Item) i;

                    if (it.Graphic == graphic && it.Hue == hue)
                    {
                        item = it;
                    }

                    if (SerialHelper.IsValid(it.Container))
                    {
                        Item found = it.FindItem(graphic, hue);

                        if (found != null)
                        {
                            item = found;
                        }
                    }
                }
            }

            return item;
        }

        public Item GetItemByGraphic(ushort graphic, bool deepsearch = false)
        {
            for (LinkedObject i = Items; i != null; i = i.Next)
            {
                var item = (Item) i;

                if (item.Graphic == graphic)
                {
                    return item;
                }

                if (deepsearch && !item.IsEmpty)
                {
                    for (LinkedObject ic = Items; ic != null; ic = ic.Next)
                    {
                        var childItem = (Item) ic;

                        Item res = childItem.GetItemByGraphic(graphic, deepsearch);

                        if (res != null)
                        {
                            return res;
                        }
                    }
                }
            }

            return null;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public virtual Item FindItemByLayer(Layer layer)
        {
            for (LinkedObject i = Items; i != null; i = i.Next)
            {
                var it = (Item) i;

                if (!it.IsDestroyed && it.Layer == layer)
                {
                    return it;
                }
            }

            return null;
        }

        public static implicit operator uint(Entity entity)
        {
            return entity.Serial;
        }

        public static bool operator ==(Entity e, Entity s)
        {
            return Equals(e, s);
        }

        public static bool operator !=(Entity e, Entity s)
        {
            return !Equals(e, s);
        }

        public override bool Equals(object obj) => obj is Entity ent && Equals(ent);

        public override int GetHashCode() => (int)Serial;

        public abstract void ProcessAnimation(bool evalutate = false);

        public abstract ushort GetGraphicForAnimation();
    }
}
