// SPDX-License-Identifier: BSD-2-Clause

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Xml;
using ClassicUO.Configuration;
using ClassicUO.Game.GameObjects;
using ClassicUO.Game.Managers;
using ClassicUO.Game.Managers.Hotkeys;
using ClassicUO.Game.UI.Controls;
using ClassicUO.Input;
using ClassicUO.Renderer;
using Microsoft.Xna.Framework;

namespace ClassicUO.Game.UI.Gumps
{
    public class Gump : Control
    {
        private bool isLocked = false;

        public Gump(World world, uint local, uint server)
        {
            World = world;
            LocalSerial = local;
            ServerSerial = server;
            AcceptMouseInput = false;
            AcceptKeyboardInput = false;
        }

        public string PacketGumpText { get; set; } = string.Empty;

        public World World { get; }

        public virtual bool ShouldBeSaved => true;

        public bool CanBeSaved => ShouldBeSaved && (GumpType != Gumps.GumpType.None || ServerSerial != 0);

        public virtual GumpType GumpType { get; }

        public bool InvalidateContents { get; set; }

        public uint MasterGumpSerial { get; set; }

        public float AlphaOffset = 0;

        public override void OnMouseWheel(MouseEventType delta)
        {
            base.OnMouseWheel(delta);

            if (HotKeys.IsPressed(HotKeyRegistrar.GumpOpacityId) && ProfileManager.CurrentProfile?.EnableAlphaScrollingOnGumps == true)
            {
                if (delta == MouseEventType.WheelScrollUp && Alpha < 0.99)
                {
                    AlphaOffset += 0.02f;
                    Alpha += 0.02f;
                    foreach (Control c in Children)
                    {
                        c.Alpha += 0.02f;
                        if (c.Alpha > 1) c.Alpha = 1;
                    }
                }
                else if (Alpha > 0.1)
                {
                    AlphaOffset -= 0.02f;
                    Alpha -= 0.02f;
                    foreach (Control c in Children)
                        c.Alpha -= 0.02f;
                }
            }
        }

        public virtual bool IsLocked
        {
            get { return isLocked; }
            set
            {
                isLocked = value;
                if (isLocked)
                {
                    CanMove = false;
                    CanCloseWithRightClick = false;
                }
                else
                {
                    CanMove = true;
                    CanCloseWithRightClick = true;
                }
                OnLockedChanged();
            }
        }

        public bool CanBeLocked { get; set; } = true;

        public override void Update()
        {
            if (InvalidateContents)
            {
                UpdateContents();
                InvalidateContents = false;
            }

            if (ActivePage == 0)
            {
                ActivePage = 1;
            }

            base.Update();
        }

        public override void Dispose()
        {
            if (IsDisposed)
                return;

            Item it = World.Items.Get(LocalSerial);

            if (it != null && it.Opened)
                it.Opened = false;

            base.Dispose();
        }

        public override void OnMouseUp(int x, int y, MouseButtonType button)
        {
            base.OnMouseUp(x, y, button);
            if (CanBeLocked && (HotKeys.IsPressed(HotKeyRegistrar.GumpLockId) || Controller.Button_LeftTrigger) && UIManager.MouseOverControl != null && (UIManager.MouseOverControl == this || UIManager.MouseOverControl.RootParent == this))
            {
                IsLocked ^= true;
            }
        }

        public virtual void Save(XmlTextWriter writer)
        {
            writer.WriteAttributeString("type", ((int)GumpType).ToString());
            writer.WriteAttributeString("x", X.ToString());
            writer.WriteAttributeString("y", Y.ToString());
            writer.WriteAttributeString("serial", LocalSerial.ToString());
            writer.WriteAttributeString("serverSerial", ServerSerial.ToString());
            writer.WriteAttributeString("isLocked", isLocked.ToString());
            writer.WriteAttributeString("alphaOffset", AlphaOffset.ToString());
        }

        public void CenterXInScreen()
        {
            // Width is already in logical UI space, so only the window bounds need converting.
            // (The previous form multiplied Width by RenderScale, double-counting it and
            // mis-centering whenever the game scale was not 1.0.)
            X = (ScaleHelper.LogicalWindowWidth - Width) / 2;
        }

        public void CenterYInScreen()
        {
            // Height is already in logical UI space; see CenterXInScreen for the double-count fix.
            Y = (ScaleHelper.LogicalWindowHeight - Height) / 2;
        }

        public void CenterXInViewPort()
        {
            Camera camera = Client.Game.Scene.Camera;
            X = camera.Bounds.X + ((camera.Bounds.Width - Width) / 2);
        }

        public void CenterYInViewPort()
        {
            Camera camera = Client.Game.Scene.Camera;
            Y = camera.Bounds.Y + ((camera.Bounds.Height - Height) / 2);
        }

        public Gump CenterInViewPort()
        {
            CenterXInViewPort();
            CenterYInViewPort();
            return this;
        }

        public void SetInScreen()
        {
            // Gump coordinates live in logical UI space; clamp against the logical window bounds so
            // the dead space revealed by a scale-down (scale < 1) stays usable for gump placement.
            // The physical window bounds are RenderScale smaller than the logical ones in that case,
            // so clamping to them would trap gumps inside the shrunken world view.
            int windowWidth = ScaleHelper.LogicalWindowWidth;
            int windowHeight = ScaleHelper.LogicalWindowHeight;

            int halfWidth = Width / 2;
            int halfHeight = Height / 2;

            int newX = (int)MathHelper.Clamp(X, -halfWidth, windowWidth - halfWidth);
            int newY = (int)MathHelper.Clamp(Y, -halfHeight, windowHeight - halfHeight);

            X = newX;
            Y = newY;
        }

        /// <summary>
        /// Moves this gump to the first free slot at or below <paramref name="start"/>, stepping
        /// down past any gump in <paramref name="others"/> it would overlap and wrapping into a new
        /// column when it reaches the viewport edge. When <paramref name="anchor"/> is set and this
        /// gump is <see cref="AnchorableGump"/>, it is also attached to the gump it lands beside.
        /// </summary>
        /// <param name="others">The gumps already on screen that this one should avoid.</param>
        /// <param name="start">The preferred position, reused as the column/row origin when wrapping.</param>
        /// <param name="anchor">Whether to anchor to the gump this one comes to rest beside.</param>
        public void StackBelowExisting(IEnumerable<Gump> others, Point start, bool anchor = false)
        {
            int offset = anchor ? 0 : 2;
            Location = start;

            foreach (
                Gump existing in others
                    .Where(g => g != this && !g.IsDisposed)
                    .OrderBy(g => g.ScreenCoordinateX)
                    .ThenBy(g => g.ScreenCoordinateY)
            )
            {
                if (!existing.Bounds.Intersects(Bounds))
                {
                    continue;
                }

                Y = existing.Bounds.Bottom + offset;

                if (Y >= Client.Game.Scene.Camera.Bounds.Bottom - 100)
                {
                    Y = start.Y;
                    X = existing.Bounds.Right + offset;
                }

                if (X >= Client.Game.Scene.Camera.Bounds.Right - 100)
                {
                    X = start.X;
                }

                if (anchor && this is AnchorableGump anchorable)
                {
                    anchorable.TryAttacheToExist();
                }
            }
        }

        public virtual void Restore(XmlElement xml)
        {
            if (bool.TryParse(xml.GetAttribute("isLocked"), out bool lockedStatus))
                IsLocked = lockedStatus;
            if (float.TryParse(xml.GetAttribute("alphaOffset"), out float alpha))
            {
                AlphaOffset = alpha;
                Alpha += alpha;
                foreach (Control c in Children)
                    c.Alpha += alpha;
            }
        }

        public void RequestUpdateContents() => InvalidateContents = true;

        protected virtual void UpdateContents()
        {
        }

        protected override void OnDragEnd(int x, int y)
        {
            Point position = Location;
            int halfWidth = Width - (Width >> 2);
            int halfHeight = Height - (Height >> 2);

            if (X < -halfWidth)
            {
                position.X = -halfWidth;
            }

            if (Y < -halfHeight)
            {
                position.Y = -halfHeight;
            }

            if (X > ScaleHelper.LogicalWindowWidth - (Width - halfWidth))
            {
                position.X = ScaleHelper.LogicalWindowWidth - (Width - halfWidth);
            }

            if (Y > ScaleHelper.LogicalWindowHeight - (Height - halfHeight))
            {
                position.Y = ScaleHelper.LogicalWindowHeight - (Height - halfHeight);
            }

            Location = position;
        }

        protected override void OnMove(int x, int y)
        {
            base.OnMove(x, y);

            SetInScreen();
        }

        protected virtual void OnLockedChanged()
        {
        }

        public override bool Draw(UltimaBatcher2D batcher, int x, int y) => IsVisible && base.Draw(batcher, x, y);

        public override void OnButtonClick(int buttonID)
        {
            if (!IsDisposed && LocalSerial != 0)
            {
                var switches = new List<uint>();
                var entries = new List<Tuple<ushort, string>>();

                foreach (Control control in Children)
                {
                    switch (control)
                    {
                        case Checkbox checkbox when checkbox.IsChecked:
                            switches.Add(control.LocalSerial);

                            break;

                        case StbTextBox textBox:
                            string text = textBox.Text ?? string.Empty;
                            if (textBox is not LongTextBox && text.Length > 239)
                            {
                                text = text.Substring(0, 239);
                            }
                            entries.Add(Tuple.Create((ushort)textBox.LocalSerial, text));
                            break;
                    }
                }

                // 0xB1 uses a 16-bit byte length, including its header and both counts.
                long length = 23 + switches.Count * 4L;
                foreach (var entry in entries)
                {
                    length += 4 + entry.Item2.Length * 2L;
                }
                if (length > ushort.MaxValue)
                {
                    GameActions.Print(World, TazLang.Get("gump_response_too_long", "Response too long. Shorten the text before submitting."));
                    return;
                }

                GameActions.ReplyGump
                (
                    World,
                    LocalSerial,
                    // Seems like MasterGump serial does not work as expected.
                    /*MasterGumpSerial != 0 ? MasterGumpSerial :*/ ServerSerial,
                    buttonID,
                    switches.ToArray(),
                    entries.ToArray()
                );

                if (CanMove)
                {
                    UIManager.SavePosition(ServerSerial, Location);
                }
                else
                {
                    UIManager.RemovePosition(ServerSerial);
                }

                Dispose();
            }
        }

        public override void CloseWithRightClick()
        {
            if (!CanCloseWithRightClick)
            {
                return;
            }

            if (ServerSerial != 0)
            {
                OnButtonClick(0);
            }

            base.CloseWithRightClick();
        }

        public override void ChangePage(int pageIndex) =>
            // For a gump, Page is the page that is drawing.
            ActivePage = pageIndex;
    }
}
