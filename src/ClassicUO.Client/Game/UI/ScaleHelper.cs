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

        /// <summary>A share of the logical viewport, bounded by <paramref name="floor"/>/<paramref name="ceiling"/></summary>
        /// <param name="widthFraction">Share of the viewport width, 0-1</param>
        /// <param name="heightFraction">Share of the viewport height, 0-1</param>
        /// <param name="floor">Smallest size worth opening at, or null for none</param>
        /// <param name="ceiling">Largest size worth opening at, or null for none</param>
        /// <returns>The size, in logical UI space</returns>
        /// <remarks>
        /// Later bounds win: <paramref name="ceiling"/>, then <paramref name="floor"/>, then the
        /// viewport. A contradictory pair is resolved rather than thrown, and the result never exceeds
        /// the screen - a window larger than the screen cannot be dragged back.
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

        /// <summary>Sizes a resizable window to a share of the viewport</summary>
        /// <param name="window">Window to size; its <c>Width</c>/<c>Height</c> are assigned</param>
        /// <param name="widthFraction">Share of the viewport width, 0-1</param>
        /// <param name="heightFraction">Share of the viewport height, 0-1</param>
        /// <param name="floor">Smallest size worth opening at, or null for none</param>
        /// <param name="ceiling">Largest size worth opening at, or null to stop at the window's resize limit</param>
        /// <remarks>
        /// Reads the window's own <c>Props.Resize</c> limits, so set those first. They are hard limits -
        /// the layout enforces them too - so a resize minimum wider than the viewport beats the viewport
        /// cap that <see cref="ViewportFraction"/> applied.
        /// <para>
        /// Assigns <c>Width</c>/<c>Height</c>, which is what a resize drag writes to. Call before wiring
        /// <c>Props.InitialSizeStore</c>, or a remembered size loses to this default.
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
