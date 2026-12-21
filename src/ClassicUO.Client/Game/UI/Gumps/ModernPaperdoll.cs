using ClassicUO.Assets;
using ClassicUO.Configuration;
using ClassicUO.Game.Data;
using ClassicUO.Game.GameObjects;
using ClassicUO.Game.Managers;
using ClassicUO.Game.Scenes;
using ClassicUO.Game.UI.Controls;
using ClassicUO.Input;
using ClassicUO.Renderer;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml;
using System.IO;
using ClassicUO.Game.Managers.Structs;
using ClassicUO.Utility;


namespace ClassicUO.Game.UI.Gumps
{
    public class ModernPaperdoll : AnchorableGump
    {
        #region CONST
        private const int WIDTH = 250, HEIGHT = 380;
        private const int CELL_SPACING = 2, TOP_SPACING = 40;
        private Texture2D MordernPaperdollGump;

        private void InitializeTexture()
        {
            if (MordernPaperdollGump == null)
            {
                ExternalImageLoader.Instance.TryGetEmbeddedTexture("modern-paperdollgump.png", out MordernPaperdollGump);
            }
        }
        #endregion

        #region VARS
        private readonly Dictionary<Layer[], ItemSlot> itemLayerSlots;
        private Label titleLabel;
        private static int lastX = 100, lastY = 100;
        private GumpPicBase backgroundImage;
        #endregion

        public override GumpType GumpType => GumpType.PaperDoll;

        public ModernPaperdoll(World world, uint localSerial) : base(world, localSerial, 0)
        {
            #region SET VARS
            AcceptMouseInput = true;
            CanMove = true;
            CanCloseWithRightClick = true;
            AnchorType = ProfileManager.CurrentProfile.ModernPaperdollAnchorEnabled ? ANCHOR_TYPE.NONE : ANCHOR_TYPE.DISABLED;
            Width = WIDTH;
            Height = HEIGHT;
            GroupMatrixHeight = Height;
            GroupMatrixWidth = Width;
            if (ProfileManager.CurrentProfile != null)
            {
                lastX = ProfileManager.CurrentProfile.ModernPaperdollPosition.X;
                lastY = ProfileManager.CurrentProfile.ModernPaperdollPosition.Y;
                IsLocked = ProfileManager.CurrentProfile.PaperdollLocked;
            }
            X = lastX;
            Y = lastY;

            itemLayerSlots = new Dictionary<Layer[], ItemSlot>();
            #endregion

            InitializeTexture();
            Add(backgroundImage = new EmbeddedGumpPic(0, 0, MordernPaperdollGump, ProfileManager.CurrentProfile.ModernPaperDollHue));

            var _menuHit = new HitBox(Width - 26, 1, 25, 16, alpha: 0f);
            Add(_menuHit);
            _menuHit.SetTooltip("Open paperdoll menu");
            _menuHit.MouseUp += (sender, e) =>
            {
                if (e.Button == MouseButtonType.Left)
                {
                    UIManager.GetGump<MenuGump>()?.Dispose();
                    UIManager.Add(new MenuGump(world, Mouse.Position.X - 145, Mouse.Position.Y - 5, localSerial));
                }
            };

            #region SET UP ITEM SLOTS
            ItemSlot _;

            _ = new ItemSlot(world, 35, 35, new Layer[] { Layer.Earrings }) { X = 100 - 35 - CELL_SPACING, Y = TOP_SPACING + 15 };
            itemLayerSlots.Add(_.Layers, _); //Earrings

            _ = new ItemSlot(world, 50, 50, new Layer[] { Layer.Helmet }) { X = 100, Y = TOP_SPACING };
            itemLayerSlots.Add(_.Layers, _); //Head

            _ = new ItemSlot(world, 35, 35, new Layer[] { Layer.Neck }) { X = 150 + CELL_SPACING, Y = TOP_SPACING + 15 };
            itemLayerSlots.Add(_.Layers, _); //Amulet


            _ = new ItemSlot(world, 50, 75, new Layer[] { Layer.OneHanded }) { X = 50 - CELL_SPACING, Y = 50 + CELL_SPACING + TOP_SPACING };
            itemLayerSlots.Add(_.Layers, _); //L Wep

            _ = new ItemSlot(world, 50, 75, new Layer[] { Layer.Torso }) { X = 100, Y = 50 + CELL_SPACING + TOP_SPACING };
            itemLayerSlots.Add(_.Layers, _); //Chest

            _ = new ItemSlot(world, 50, 75, new Layer[] { Layer.TwoHanded }) { X = 150 + CELL_SPACING, Y = 50 + CELL_SPACING + TOP_SPACING };
            itemLayerSlots.Add(_.Layers, _); //R Wep


            _ = new ItemSlot(world, 50, 50, new Layer[] { Layer.Arms }) { X = 50 - CELL_SPACING, Y = 125 + CELL_SPACING + TOP_SPACING };
            itemLayerSlots.Add(_.Layers, _); //Arms

            _ = new ItemSlot(world, 50, 50, new Layer[] { Layer.Robe }) { X = 100, Y = 125 + CELL_SPACING + TOP_SPACING };
            itemLayerSlots.Add(_.Layers, _); //Robe

            _ = new ItemSlot(world, 50, 50, new Layer[] { Layer.Cloak }) { X = 150 + CELL_SPACING, Y = 125 + CELL_SPACING + TOP_SPACING };
            itemLayerSlots.Add(_.Layers, _); //Cloak


            _ = new ItemSlot(world, 35, 35, new Layer[] { Layer.Ring }) { X = 50 - CELL_SPACING, Y = 175 + CELL_SPACING + TOP_SPACING };
            itemLayerSlots.Add(_.Layers, _); //Ring

            _ = new ItemSlot(world, 80, 35, new Layer[] { Layer.Waist }) { X = 85, Y = 175 + CELL_SPACING + TOP_SPACING };
            itemLayerSlots.Add(_.Layers, _); //Belt

            _ = new ItemSlot(world, 35, 35, new Layer[] { Layer.Bracelet }) { X = 165 + CELL_SPACING, Y = 175 + CELL_SPACING + TOP_SPACING };
            itemLayerSlots.Add(_.Layers, _); //Bracelet


            _ = new ItemSlot(world, 50, 50, new Layer[] { Layer.Gloves }) { X = 50 - CELL_SPACING, Y = 210 + CELL_SPACING + TOP_SPACING };
            itemLayerSlots.Add(_.Layers, _); //Gloves

            _ = new ItemSlot(world, 50, 50, new Layer[] { Layer.Pants }) { X = 100, Y = 210 + CELL_SPACING + TOP_SPACING };
            itemLayerSlots.Add(_.Layers, _); //Legs

            _ = new ItemSlot(world, 50, 50, new Layer[] { Layer.Shoes }) { X = 150 + CELL_SPACING, Y = 210 + CELL_SPACING + TOP_SPACING };
            itemLayerSlots.Add(_.Layers, _); //Boots



            _ = new ItemSlot(world, 33, 34, new Layer[] { Layer.Talisman }) { X = 3, Y = 225 + CELL_SPACING + TOP_SPACING };
            itemLayerSlots.Add(_.Layers, _); //Talisman

            _ = new ItemSlot(world, 33, 34, new Layer[] { Layer.Backpack }) { X = Width - 36, Y = 225 + CELL_SPACING + TOP_SPACING };
            itemLayerSlots.Add(_.Layers, _); //Backpack


            _ = new ItemSlot(world, 24, 24, new Layer[] { Layer.Tunic }) { X = 8, Y = 163 + CELL_SPACING + TOP_SPACING };
            itemLayerSlots.Add(_.Layers, _);

            _ = new ItemSlot(world, 24, 24, new Layer[] { Layer.Shirt }) { X = 8, Y = 193 + CELL_SPACING + TOP_SPACING };
            itemLayerSlots.Add(_.Layers, _);


            _ = new ItemSlot(world, 24, 24, new Layer[] { Layer.Skirt }) { X = Width - 32, Y = 163 + CELL_SPACING + TOP_SPACING };
            itemLayerSlots.Add(_.Layers, _);

            _ = new ItemSlot(world, 24, 24, new Layer[] { Layer.Legs }) { X = Width - 32, Y = 193 + CELL_SPACING + TOP_SPACING };
            itemLayerSlots.Add(_.Layers, _);
            #endregion

            BuildLayerSlots();

            var _virtueHitBox = new HitBox((WIDTH / 2) - 16, 1, 32, 32, "Virtues menu", 0f);
            _virtueHitBox.MouseDoubleClick += (s, e) =>
            {
                GameActions.ReplyGump
                (
                    World,
                    World.Player,
                    0x000001CD,
                    0x00000001,
                    new[]
                    {
                        LocalSerial
                    },
                    new Tuple<ushort, string>[0]
                );
            };
            Add(_virtueHitBox);

            Add(titleLabel = new Label("", true, 0xffff, maxwidth: WIDTH - 30, align: TEXT_ALIGN_TYPE.TS_CENTER) { X = 15, Y = 273 + CELL_SPACING + TOP_SPACING, AcceptMouseInput = false });

            var _minHit = new HitBox(1, 1, 14, 18, alpha: 0f);
            _minHit.SetTooltip("Minimize paperdoll");
            _minHit.MouseUp += (s, e) =>
            {
                Dispose();
                UIManager.Add(new MinimizedPaperdoll(world, LocalSerial) { X = X, Y = Y });
            };
            Add(_minHit);

            RequestUpdateContents();
        }

        public void UpdateTitle(string text) => titleLabel.Text = text;

        private void BuildLayerSlots()
        {
            foreach (KeyValuePair<Layer[], ItemSlot> layerSlot in itemLayerSlots)
            {
                Add(layerSlot.Value);
            }
        }

        public void HandleObjectMessage(Entity parent, string text, ushort hue)
        {
            if (parent != null)
                foreach (ItemSlot layerSlot in itemLayerSlots.Values)
                    if (layerSlot.Item != null && layerSlot.Item.Serial == parent.Serial)
                    {
                        layerSlot.AddText(text, hue);
                        return;
                    }
        }

        protected override void UpdateContents()
        {
            base.UpdateContents();
            if (World.Player == null)
                return;

            foreach (KeyValuePair<Layer[], ItemSlot> layerSlot in itemLayerSlots)
            {
                layerSlot.Value.ClearItems();

                foreach (Layer layer in layerSlot.Key)
                {
                    Item i = World.Player.FindItemByLayer(layer);
                    if (i != null && i.IsLootable)
                    {
                        layerSlot.Value.AddItem(World, this, i);
                    }
                }
            }

            UIManager.GetGump<CharacterPreview>()?.PaperDollPreview.RequestUpdate();

            Mobile m = World.Mobiles.Get(LocalSerial);
            if (m != null)
                UpdateTitle(m.Title);
        }

        public void UpdateOptions()
        {
            backgroundImage.Hue = ProfileManager.CurrentProfile.ModernPaperDollHue;
            AnchorType = ProfileManager.CurrentProfile.ModernPaperdollAnchorEnabled ? ANCHOR_TYPE.NONE : ANCHOR_TYPE.DISABLED;
            foreach (KeyValuePair<Layer[], ItemSlot> layerSlot in itemLayerSlots)
            {
                layerSlot.Value.UpdateOptions();
            }
        }

        public static void UpdateAllOptions() => UIManager.ForEach<ModernPaperdoll>(p => p.UpdateOptions());

        protected override void OnMove(int x, int y)
        {
            if (X != lastX || Y != lastY)
          {
              lastX = X;
              lastY = Y;
              if (ProfileManager.CurrentProfile != null)
                  ProfileManager.CurrentProfile.ModernPaperdollPosition = new Point(X, Y);
          }
        }

        public override void Dispose()
        {
            if (ProfileManager.CurrentProfile != null)
                ProfileManager.CurrentProfile.ModernPaperdollPosition = new Point(X, Y);
            lastX = X;
            lastY = Y;

            base.Dispose();
            //World.OPL.OPLOnReceive -= OPL_OnOPLReceive;
        }

        public override void Restore(XmlElement xml)
        {
            base.Restore(xml);
            if (ProfileManager.CurrentProfile != null)
            {
                X = lastX = ProfileManager.CurrentProfile.ModernPaperdollPosition.X;
                Y = lastY = ProfileManager.CurrentProfile.ModernPaperdollPosition.Y;
            }
        }

        public override void OnMouseUp(int x, int y, MouseButtonType button)
        {
            base.OnMouseUp(x, y, button);

            if (Client.Game.UO.GameCursor.ItemHold.Enabled)
            {
                if (LocalSerial == World.Player.Serial)
                {
                    if (SelectedObject.Object is Item item && (item.Layer == Layer.Backpack || item.ItemData.IsContainer))
                    {
                        GameActions.DropItem
                        (
                            Client.Game.UO.GameCursor.ItemHold.Serial,
                            0xFFFF,
                            0xFFFF,
                            0,
                            item.Serial
                        );

                        Mouse.CancelDoubleClick = true;
                    }
                    else
                    {
                        if (Client.Game.UO.GameCursor.ItemHold.ItemData.IsWearable)
                        {
                            Item equipment = World.Player.FindItemByLayer((Layer)Client.Game.UO.GameCursor.ItemHold.ItemData.Layer);
                            ItemHold itemHold = Client.Game.UO.GameCursor.ItemHold;

                            if (equipment == null)
                            {
                                if (ProfileManager.CurrentProfile.QueueManualItemMoves && !itemHold.PickupSent)
                                {
                                    var mr = new MoveRequest(
                                        itemHold.Serial,
                                        World.Player,
                                        layer: (Layer)itemHold.ItemData.Layer,
                                        moveType: MoveType.Equip,
                                        source: itemHold.ToMoveSource()
                                    );
                                    ObjectActionQueue.Instance.Enqueue(mr.ToObjectActionQueueItem(), ActionPriority.EquipItem);
                                    itemHold.Clear();
                                }
                                else
                                    GameActions.Equip(World, World.Player);

                                Mouse.CancelDoubleClick = true;
                            }
                            else if (ProfileManager.GlobalSettings.SwapEquippedOnPaperdollDrop)
                            {
                                GameActions.QueueEquipSwap(
                                    World,
                                    World.Player,
                                    (Layer)Client.Game.UO.GameCursor.ItemHold.ItemData.Layer,
                                    equipment.Serial
                                );
                                Mouse.CancelDoubleClick = true;
                            }
                        }
                    }
                }
            }
            else if (World.TargetManager.IsTargeting)
            {
                if (SelectedObject.Object is Item item)
                {
                    World.TargetManager.Target(item.Serial);
                    Mouse.CancelDoubleClick = true;
                    Mouse.LastLeftButtonClickTime = 0;

                    if (World.TargetManager.TargetingState == CursorTarget.SetTargetClientSide)
                    {
                        UIManager.Add(new InspectorGump(World, item));
                    }
                }
            }
        }

        private class ItemSlot : Control
        {
            public Item Item;
            public readonly Layer[] Layers;

            private readonly Area _itemArea;
            private readonly AlphaBlendControl _durabilityBar;
            private readonly World _world;
            private readonly List<SimpleTimedTextGump> _timedTexts = [];

            public ItemSlot(World world, int width, int height, Layer[] layers)
            {
                _world = world;
                AcceptMouseInput = true;
                CanMove = true;
                // Right clicks are propagated back to the paperdoll to allow right click close anywhere
                CanCloseWithRightClick = true;
                Width = width;
                Height = height;

                Add(_itemArea = new Area(false) { Width = Width, Height = Height, AcceptMouseInput = true, CanMove = true });
                _itemArea.SetTooltip(StringHelper.AddSpaceBeforeCapital(layers[0].ToString()));

                Add(_durabilityBar = new AlphaBlendControl(0.75f) { Width = 7, Height = Height, Hue = ProfileManager.CurrentProfile.ModernPaperDollDurabilityHue, IsVisible = false });

                this.Layers = layers;
            }

            public void AddText(string text, ushort hue)
            {
                var timedText = new SimpleTimedTextGump(_world, text, (uint)hue, TimeSpan.FromSeconds(2), 200)
                {
                    X = ScreenCoordinateX,
                    Y = ScreenCoordinateY
                };

                // Remove disposed timed texts
                _timedTexts.RemoveAll(tt => tt == null || tt.IsDisposed);

                // Adjust the Y position of existing timed texts
                foreach (SimpleTimedTextGump tt in _timedTexts)
                    tt.Y -= timedText.Height + 5;

                _timedTexts.Add(timedText);
                UIManager.Add(timedText);
            }

            public void UpdateOptions() => _durabilityBar.Hue = ProfileManager.CurrentProfile.ModernPaperDollDurabilityHue;

            public void AddItem(World world, Gump gump, Item item)
            {
                Item = item;
                _itemArea.Add(new ItemGumpFixed(world, gump, item, Width, Height) { HighlightOnMouseOver = false });
                UpdateDurability(item);
            }

            private void UpdateDurability(Item item)
            {
                if (IsDisposed || _durabilityBar.IsDisposed || item == null)
                {
                    _durabilityBar.IsVisible = false;
                    return;
                }

                _durabilityBar.Hue = ProfileManager.CurrentProfile.ModernPaperDollDurabilityHue;

                if (_world.DurabilityManager.TryGetDurability(item.Serial, out DurabilityInfo durability))
                {
                    if (durability.Percentage > (float)ProfileManager.CurrentProfile.ModernPaperDoll_DurabilityPercent / (float)100)
                    {
                        _durabilityBar.IsVisible = false;
                        return;
                    }
                    _durabilityBar.Height = (int)(Height * durability.Percentage);
                    _durabilityBar.Y = Height - _durabilityBar.Height;
                    _durabilityBar.IsVisible = true;
                }
                else
                {
                    _durabilityBar.IsVisible = false;
                }
            }

            public void ClearItems()
            {
                _itemArea.Children.Clear();
                UpdateDurability(null);
                Item = null;
            }

            public override void OnMouseDown(int x, int y, MouseButtonType button)
            {
                ConditionalRequestContextMenuForSlot(x, y, button);
                base.OnMouseDown(x, y, button);
            }

            public override void OnMouseUp(int x, int y, MouseButtonType button)
            {
                base.OnMouseUp(x, y, button);
                Parent?.InvokeMouseUp(new Point(x, y), button);
            }

            /// <summary>
            ///     Requests a context menu (popup) for the item in the clicked slot
            /// </summary>
            /// <param name="x">The click's X coordinate, in relation to the slot itself</param>
            /// <param name="y">The click's Y coordinate, in relation to the slot itself</param>
            /// <param name="button">The clicked mouse button. Context menus are requested only for left clicks</param>
            private void ConditionalRequestContextMenuForSlot(int x, int y, MouseButtonType button)
            {
                if (!_world.InGame || Item == null || button != MouseButtonType.Left)
                    return;

                // A press used to drop a held item or to satisfy a targeting cursor must not be
                // treated as a single-click on the slotted item.
                if (Client.Game.UO.GameCursor.ItemHold.Enabled || _world.TargetManager.IsTargeting)
                    return;

                if (_world.DelayedObjectClickManager.IsEnabled)
                    return;

                // Dispatch a request to get the context menu for the item
                _world.DelayedObjectClickManager.Set(
                    Item.Serial,
                    x,
                    y,
                    Time.Ticks + Mouse.MOUSE_DELAY_DOUBLE_CLICK
                );
            }
        }

        private class ItemGumpFixed : ItemGump
        {
            public readonly Item item;

            public ItemGumpFixed(World world, Gump gump, Item item, int w, int h) : base
            (
                gump,
                item.Serial,
                item.DisplayedGraphic,
                item.Hue,
                item.X,
                item.Y
            )
            {
                if ((Layer)item.ItemData.Layer == Layer.Backpack && item.Container == world.Player.Serial)
                    CanPickUp = false;

                Width = w;
                Height = h;
                WantUpdateSize = false;
                CanCloseWithRightClick = true;

                this.item = item;
            }

            private static ushort GetAnimID(ushort graphic, ushort animID, bool isfemale)
            {
                int offset = isfemale ? Constants.FEMALE_GUMP_OFFSET : Constants.MALE_GUMP_OFFSET;

                if (Client.Game.UO.Version >= Utility.ClientVersion.CV_7000 && animID == 0x03CA                          // graphic for dead shroud
                                                            && (graphic == 0x02B7 || graphic == 0x02B6)) // dead gargoyle graphics
                {
                    animID = 0x0223;
                }

                Client.Game.UO.Animations.ConvertBodyIfNeeded(ref graphic);

                if (Client.Game.UO.FileManager.Animations.EquipConversions.TryGetValue(graphic, out Dictionary<ushort, EquipConvData> dict))
                {
                    if (dict.TryGetValue(animID, out EquipConvData data))
                    {
                        if (data.Gump > Constants.MALE_GUMP_OFFSET)
                        {
                            animID = (ushort)(data.Gump >= Constants.FEMALE_GUMP_OFFSET ? data.Gump - Constants.FEMALE_GUMP_OFFSET : data.Gump - Constants.MALE_GUMP_OFFSET);
                        }
                        else
                        {
                            animID = data.Gump;
                        }
                    }
                }

                if (animID + offset > GumpsLoader.MAX_GUMP_DATA_INDEX_COUNT || Client.Game.UO.Gumps.GetGump((ushort)(animID + offset)).Texture == null)
                {
                    // inverse
                    offset = isfemale ? Constants.MALE_GUMP_OFFSET : Constants.FEMALE_GUMP_OFFSET;
                }

                return (ushort)(animID + offset);
            }

            public override bool Draw(UltimaBatcher2D batcher, int x, int y)
            {
                if (item == null)
                {
                    Dispose();
                }

                if (IsDisposed)
                {
                    return false;
                }

                Vector3 hueVector = ShaderHueTranslator.GetHueVector
                (
                    MouseIsOver && HighlightOnMouseOver ? 0x0035 : item.Hue,
                    item.ItemData.IsPartialHue,
                    1,
                    true
                );

                ref readonly SpriteInfo texture = ref Client.Game.UO.Arts.GetArt((uint)item.DisplayedGraphic);
                Rectangle _rect = Client.Game.UO.Arts.GetRealArtBounds((uint)item.DisplayedGraphic);


                var _originalSize = new Point(Width, Height);
                var _point = new Point((Width >> 1) - (_originalSize.X >> 1), (Height >> 1) - (_originalSize.Y >> 1));

                if (_rect.Width < Width)
                {
                    _originalSize.X = _rect.Width;
                    _point.X = (Width >> 1) - (_originalSize.X >> 1);
                }

                if (_rect.Height < Height)
                {
                    _originalSize.Y = _rect.Height;
                    _point.Y = (Height >> 1) - (_originalSize.Y >> 1);
                }

                if (_rect.Width > Width)
                {
                    _originalSize.X = Width;
                    _point.X = 0;
                }

                if (_rect.Height > Height)
                {
                    _originalSize.Y = Height;
                    _point.Y = 0;
                }

                if (texture.Texture != null)
                {
                    batcher.Draw
                    (
                        texture.Texture,
                        new Rectangle
                        (
                            x + _point.X,
                            y + _point.Y,
                            _originalSize.X,
                            _originalSize.Y
                        ),
                        new Rectangle
                        (
                            texture.UV.X + _rect.X,
                            texture.UV.Y + _rect.Y,
                            _rect.Width,
                            _rect.Height
                        ),
                        hueVector
                    );

                    return true;
                }

                return false;
            }

            public override bool Contains(int x, int y) => true;
        }

        private class MenuButton : Control
        {
            public MenuButton(int width, uint hue, float alpha, string tooltip = "")
            {
                Width = width;
                Height = 16;
                AcceptMouseInput = true;
                var _ = new Area() { Width = Width, Height = Height, AcceptMouseInput = false };

                Add(_);
                Add(new Line(2, 2, Width - 4, 2, hue) { Alpha = alpha, AcceptMouseInput = false });
                Add(new Line(2, 7, Width - 4, 2, hue) { Alpha = alpha, AcceptMouseInput = false });
                Add(new Line(2, 12, Width - 4, 2, hue) { Alpha = alpha, AcceptMouseInput = false });
                SetTooltip(tooltip);
                //_.SetTooltip(tooltip);
            }

            public override bool Contains(int x, int y) => true;
        }

        private class MenuGump : Gump
        {
            public MenuGump(World world, int x, int y, uint localSerial) : base(world, localSerial, 0)
            {
                X = x;
                Y = y;
                Width = 150;
                Height = 281;
                AcceptMouseInput = true;

                Add(new AlphaBlendControl(0.85f) { Width = Width, Height = Height, AcceptMouseInput = false });

                int i = 1;

                var preview = new NiceButton(1, 1, Width - 2, 20, ButtonAction.Activate, "Preview");
                preview.MouseUp += (s, e) =>
                {
                    if (e.Button == MouseButtonType.Left)
                    {
                        UIManager.GetGump<CharacterPreview>()?.Dispose();
                        UIManager.Add(new CharacterPreview(world, localSerial) { X = 100, Y = 100 });
                    }
                };
                Add(preview);

                var help = new NiceButton(1, 1 + 20 * i++, Width - 2, 20, ButtonAction.Activate, "Help");
                help.MouseUp += (s, e) =>
                {
                    if (e.Button == MouseButtonType.Left)
                    {
                        GameActions.RequestHelp();
                    }
                };
                Add(help);

                var options = new NiceButton(1, 1 + 20 * i++, Width - 2, 20, ButtonAction.Activate, "Options");
                options.MouseUp += (s, e) =>
                {
                    if (e.Button == MouseButtonType.Left)
                    {
                        GameActions.OpenSettings(world);
                    }
                };
                Add(options);

                var logout = new NiceButton(1, 1 + 20 * i++, Width - 2, 20, ButtonAction.Activate, "Log Out");
                logout.MouseUp += (s, e) =>
                {
                    if (e.Button == MouseButtonType.Left)
                    {
                        Client.Game.GetScene<GameScene>()?.RequestQuitGame();
                    }
                };
                Add(logout);

                var quests = new NiceButton(1, 1 + 20 * i++, Width - 2, 20, ButtonAction.Activate, "Quests");
                quests.MouseUp += (s, e) =>
                {
                    if (e.Button == MouseButtonType.Left)
                    {
                        GameActions.RequestQuestMenu(world);
                    }
                };
                Add(quests);

                var skills = new NiceButton(1, 1 + 20 * i++, Width - 2, 20, ButtonAction.Activate, "Skills");
                skills.MouseUp += (s, e) =>
                {
                    if (e.Button == MouseButtonType.Left)
                    {
                        GameActions.OpenSkills(world);
                    }
                };
                Add(skills);

                var guild = new NiceButton(1, 1 + 20 * i++, Width - 2, 20, ButtonAction.Activate, "Guild");
                guild.MouseUp += (s, e) =>
                {
                    if (e.Button == MouseButtonType.Left)
                    {
                        GameActions.OpenGuildGump(world);
                    }
                };
                Add(guild);

                var peace = new NiceButton(1, 1 + 20 * i++, Width - 2, 20, ButtonAction.Activate, "Peace/War");
                peace.MouseUp += (s, e) =>
                {
                    if (e.Button == MouseButtonType.Left)
                    {
                        GameActions.ToggleWarMode(world.Player);
                    }
                };
                Add(peace);

                var durability = new NiceButton(1, 1 + 20 * i++, Width - 2, 20, ButtonAction.Activate, "Durability Tracker");
                durability.MouseUp += (s, e) =>
                {
                    if (e.Button == MouseButtonType.Left)
                    {
                        UIManager.GetGump<DurabilitysGump>()?.Dispose();
                        UIManager.Add(new DurabilitysGump(world, LocalSerial));
                    }
                };
                Add(durability);

                var status = new NiceButton(1, 1 + 20 * i++, Width - 2, 20, ButtonAction.Activate, "Status");
                status.MouseUp += (s, e) =>
                {
                    if (e.Button == MouseButtonType.Left)
                    {
                        if (LocalSerial == World.Player)
                        {
                            UIManager.GetGump<BaseHealthBarGump>(LocalSerial)?.Dispose();

                            var status = StatusGumpBase.GetStatusGump();

                            if (status == null)
                            {
                                UIManager.Add(StatusGumpBase.AddStatusGump(world, ProfileManager.CurrentProfile.StatusGumpPosition.X, ProfileManager.CurrentProfile.StatusGumpPosition.Y));
                            }
                            else
                            {
                                status.BringOnTop();
                            }
                        }
                        else
                        {
                            if (UIManager.GetGump<BaseHealthBarGump>(LocalSerial) != null)
                            {
                                return;
                            }

                            if (ProfileManager.CurrentProfile.CustomBarsToggled)
                            {
                                var bounds = new Rectangle(0, 0, HealthBarGumpCustom.HPB_WIDTH, HealthBarGumpCustom.HPB_HEIGHT_SINGLELINE);

                                UIManager.Add
                                (
                                    new HealthBarGumpCustom(world, LocalSerial)
                                    {
                                        X = Mouse.Position.X - (bounds.Width >> 1),
                                        Y = Mouse.Position.Y - 5
                                    }
                                );
                            }
                            else
                            {
                                Rectangle bounds = Client.Game.UO.Gumps.GetGump(0x0804).UV;

                                UIManager.Add
                                (
                                    new HealthBarGump(world, LocalSerial)
                                    {
                                        X = Mouse.Position.X - (bounds.Width >> 1),
                                        Y = Mouse.Position.Y - 5
                                    }
                                );
                            }
                        }
                    }
                };
                Add(status);

                var party = new NiceButton(1, 1 + 20 * i++, Width - 2, 20, ButtonAction.Activate, "Party");
                party.MouseUp += (s, e) =>
                {
                    PartyGump party = UIManager.GetGump<PartyGump>();

                    if (party == null)
                    {
                        int x = Math.Max(0, ScaleHelper.LogicalWindowWidth / 2 - 272);
                        int y = Math.Max(0, ScaleHelper.LogicalWindowHeight / 2 - 240);
                        UIManager.Add(new PartyGump(world, x, y, World.Party.CanLoot));
                    }
                    else
                    {
                        party.BringOnTop();
                    }
                };
                Add(party);

                var profileEditor = new NiceButton(1, 1 + 20 * i++, Width - 2, 20, ButtonAction.Activate, "Profile");
                profileEditor.MouseUp += (s, e) =>
                {
                    GameActions.RequestProfile(LocalSerial);
                };
                Add(profileEditor);

                var abilities = new NiceButton(1, 1 + 20 * i++, Width - 2, 20, ButtonAction.Activate, "Abilities");
                abilities.MouseUp += (s, e) =>
                {
                    if (UIManager.GetGump<RacialAbilitiesBookGump>() == null)
                    {
                        UIManager.Add(new RacialAbilitiesBookGump(world, 100, 100));
                    }
                };
                Add(abilities);

                var weaponAbilities = new NiceButton(1, 1 + 20 * i++, Width - 2, 20, ButtonAction.Activate, "Weapon abilities");
                weaponAbilities.MouseUp += (s, e) =>
                {
                    GameActions.OpenAbilitiesBook(world);
                };
                Add(weaponAbilities);

                Add(new SimpleBorder() { Width = Width, Height = Height });
            }

            protected override void OnMouseExit(int x, int y)
            {
                base.OnMouseExit(x, y);
                Dispose();
            }
        }

        private class CharacterPreview : Gump
        {
            public readonly PaperDollInteractable PaperDollPreview;
            public CharacterPreview(World world, uint localSerial) : base(world, localSerial, 0)
            {
                Width = 190;
                Height = 250;
                CanCloseWithRightClick = true;
                CanMove = true;
                AcceptMouseInput = true;
                Add(new AlphaBlendControl(0.75f) { CanCloseWithRightClick = true, CanMove = true, Width = Width, Height = Height });

                Add(PaperDollPreview = new PaperDollInteractable(0, 0, LocalSerial, null) { AcceptMouseInput = false });

                Add(new SimpleBorder() { Width = Width - 1, Height = Height - 1, Alpha = 0.85f });

            }
        }

        private class MinimizedPaperdoll : Gump
        {
            public MinimizedPaperdoll(World world, uint localSerial) : base(world, localSerial, 0)
            {
                Width = 86;
                Height = 23;
                AcceptMouseInput = true;
                CanMove = true;
                CanCloseWithRightClick = true;

                Add(new GumpPic(0, 0, 0x7EE, 0));

                Checkbox _;

                Add(_ = new Checkbox(0x00D2, 0x00D3) { X = 66, Y = 2 });
                _.IsChecked = ProfileManager.CurrentProfile.OpenModernPaperdollAtMinimizeLoc;
                _.SetTooltip("Open paperdoll at this location");
                _.MouseUp += (s, e) =>
                {
                    ProfileManager.CurrentProfile.OpenModernPaperdollAtMinimizeLoc = _.IsChecked;
                };
            }

            public override void OnMouseUp(int x, int y, MouseButtonType button)
            {
                base.OnMouseUp(x, y, button);
                if (button == MouseButtonType.Left)
                {
                    Dispose();
                    UIManager.GetGump<ModernPaperdoll>()?.Dispose();

                    var pd = new ModernPaperdoll(World, LocalSerial);

                    if (ProfileManager.CurrentProfile.OpenModernPaperdollAtMinimizeLoc)
                    {
                        pd.X = X;
                        pd.Y = Y;
                    }

                    UIManager.Add(pd);
                }
            }
        }
    }
}
