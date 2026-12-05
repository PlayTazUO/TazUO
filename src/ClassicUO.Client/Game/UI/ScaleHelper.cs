using Microsoft.Xna.Framework;

namespace ClassicUO.Game.UI
{
    /// <summary>
    /// Single source of truth for UI scaling conversions. There are three coordinate spaces in the
    /// client UI, and this helper makes the conversions between them explicit so callers stop
    /// re-deriving the math (and stop mixing the two scales up):
    ///
    /// <list type="bullet">
    /// <item><b>Design space</b> - the raw literals authored before any scaling (e.g. a control's
    /// source size, or hard-coded margins like <c>16</c>/<c>25</c>). Multiply by a gump/context-menu
    /// scale to reach Logical space.</item>
    /// <item><b>Logical UI space</b> - what <see cref="Controls.Control"/> coordinates
    /// (<c>X/Y/Width/Height</c>, <c>ScreenCoordinateX/Y</c>) and <c>Mouse.Position</c> live in. A
    /// control's gump scale is <i>already baked into</i> these values by
    /// <see cref="Controls.Control.ApplyScale"/>; the global RenderScale is <i>never</i> applied here.</item>
    /// <item><b>Physical/screen space</b> - only <c>Client.Game.Window.ClientBounds</c> lives here.
    /// Logical space is mapped onto it by the global RenderScale at blit time.</item>
    /// </list>
    ///
    /// The one rule this helper exists to protect: <b>never multiply or divide a Control coordinate
    /// by RenderScale</b> - it is already in logical space, so doing so double-counts. RenderScale is
    /// only ever used to convert the physical window bounds <i>into</i> logical space (see
    /// <see cref="LogicalWindowWidth"/>/<see cref="LogicalWindowHeight"/>).
    /// </summary>
    public static class ScaleHelper
    {
        // --- Design space -> Logical space (the baked "gump scale" multiply) ---------------------
        // Uses (int)(value * scale) truncation to stay identical with the hand-written math it replaces.

        /// <summary>
        /// Scale a design-space value by a gump/context-menu scale to get its logical-space value.
        /// </summary>
        public static int Scaled(int value, double scale) => (int)(value * scale);

        /// <summary>
        /// Scale a design-space point by a gump/context-menu scale to get its logical-space point.
        /// </summary>
        public static Point Scaled(Point p, double scale) => new Point((int)(p.X * scale), (int)(p.Y * scale));

        /// <summary>
        /// Remove a gump/context-menu scale from a logical-space value to get its design-space value.
        /// The inverse of <see cref="Scaled(int, double)"/>.
        /// </summary>
        public static int Unscaled(int value, double scale) => scale == 0 ? value : (int)(value / scale);

        // --- Physical window -> Logical space (the live "game scale" divide) ---------------------

        /// <summary>The global game/render scale that maps logical UI space onto the physical window.</summary>
        public static float RenderScale => Client.Game.RenderScale;

        /// <summary>Convert a physical pixel measurement into logical UI space.</summary>
        public static int ToLogical(int physical) => (int)(physical / RenderScale);

        /// <summary>The game window width in logical UI space (physical width with RenderScale removed).</summary>
        public static int LogicalWindowWidth => (int)(Client.Game.Window.ClientBounds.Width / RenderScale);

        /// <summary>The game window height in logical UI space (physical height with RenderScale removed).</summary>
        public static int LogicalWindowHeight => (int)(Client.Game.Window.ClientBounds.Height / RenderScale);

        // --- Viewport-relative window sizing ------------------------------------------------------

        /// <summary>
        /// A share of the logical viewport, bounded and then capped by the viewport itself.
        /// </summary>
        /// <param name="widthFraction">Share of the viewport width, 0-1.</param>
        /// <param name="heightFraction">Share of the viewport height, 0-1.</param>
        /// <param name="floor">Smallest size worth opening at, or null for none.</param>
        /// <param name="ceiling">
        /// Largest size worth opening at, or null for none. Separate from a window's resize limit, for
        /// the common case where a window may be dragged larger than it should ever open.
        /// </param>
        /// <returns>The size, in logical UI space.</returns>
        /// <remarks>
        /// Precedence, widest to narrowest: the viewport beats everything, then
        /// <paramref name="floor"/>, then <paramref name="ceiling"/>. So a window never opens larger
        /// than the screen - one that does cannot be dragged back, while one that opens with a
        /// scroller can - and a <paramref name="ceiling"/> below <paramref name="floor"/> is ignored
        /// rather than throwing.
        /// </remarks>
        public static Point ViewportFraction(
            float widthFraction,
            float heightFraction,
            Point? floor = null,
            Point? ceiling = null
        )
        {
            int viewportWidth = LogicalWindowWidth;
            int viewportHeight = LogicalWindowHeight;

            int width = (int)(viewportWidth * widthFraction);
            int height = (int)(viewportHeight * heightFraction);

            if (ceiling.HasValue)
            {
                width = System.Math.Min(width, ceiling.Value.X);
                height = System.Math.Min(height, ceiling.Value.Y);
            }

            if (floor.HasValue)
            {
                width = System.Math.Max(width, floor.Value.X);
                height = System.Math.Max(height, floor.Value.Y);
            }

            return new Point(
                System.Math.Min(width, viewportWidth),
                System.Math.Min(height, viewportHeight)
            );
        }

        /// <summary>
        /// Opens a resizable window at a share of the viewport, so one window is neither a sliver on a
        /// 4K display nor wider than a small one.
        /// </summary>
        /// <param name="window">Window to size. Its <c>Width</c>/<c>Height</c> are assigned.</param>
        /// <param name="widthFraction">Share of the viewport width, 0-1.</param>
        /// <param name="heightFraction">Share of the viewport height, 0-1.</param>
        /// <param name="floor">Smallest size worth opening at, or null for none.</param>
        /// <param name="ceiling">
        /// Largest size worth opening at, or null to let the window's resize limit be the only cap.
        /// Pass this to open smaller than the window may be dragged - a list that can be pulled out to
        /// fill a 4K display still wants a sane first impression.
        /// </param>
        /// <remarks>
        /// The window's own <c>Props.Resize</c> limits are read rather than passed in again, so a
        /// caller cannot hand out an opening size its own resize clamp would refuse. Set those limits
        /// before calling.
        /// <para>
        /// Assigns <c>Width</c>/<c>Height</c> because those are what a resize drag writes to, which
        /// means a later drag continues from this size instead of fighting it. Call before wiring
        /// <c>Props.InitialSizeStore</c>: that assignment re-reads the store and a remembered size
        /// should win over this default.
        /// </para>
        /// </remarks>
        public static void SizeToViewportFraction(
            Controls.ResizableComponents.ResizableWindow window,
            float widthFraction,
            float heightFraction,
            Point? floor = null,
            Point? ceiling = null
        )
        {
            Point size = ViewportFraction(widthFraction, heightFraction, floor, ceiling);

            window.Width = System.Math.Clamp(size.X, window.Props.Resize.MinWidth, window.Props.Resize.MaxWidth);
            window.Height = System.Math.Clamp(size.Y, window.Props.Resize.MinHeight, window.Props.Resize.MaxHeight);
        }
    }
}
