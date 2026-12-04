#nullable enable

using Microsoft.Xna.Framework;
using Myra.Graphics2D.UI;

namespace ClassicUO.Game.UI.MyraWindows.Widgets;

/// <summary>
///     A stack panel whose layout can be held still, for a panel expensive enough to measure that
///     re-measuring it every frame of a window drag is not affordable.
/// </summary>
/// <remarks>
///     Freeze on the first <c>SizeChanged</c> of a drag and thaw once it settles - a resize raises that
///     event every mouse-move tick, and each one would otherwise re-measure the whole subtree.
///     <para>
///         Same contract as <see cref="Search.SearchResultTree.IsLayoutFrozen" />, which needs it for
///         the same reason. The few lines cannot be shared between them: the hooks are
///         <c>InternalMeasure</c>/<c>InternalArrange</c>, so each has to override its own Myra base.
///     </para>
/// </remarks>
public class FreezableStackPanel : StackPanel
{
    /// <inheritdoc />
    public override Orientation Orientation { get; }

    /// <summary>
    ///     Whether layout is held at the last size that was actually measured.
    /// </summary>
    /// <remarks>
    ///     While frozen the panel is cropped rather than reflowed if the window shrinks, and
    ///     hit-testing uses the stale bounds. Both are only observable mid-drag, while the pointer
    ///     belongs to the resize handle.
    /// </remarks>
    public bool IsLayoutFrozen
    {
        get => field;
        set
        {
            if (field == value)
                return;

            field = value;

            // Thawing has to re-run the layout that was skipped: nothing marked the subtree dirty
            // while it was frozen, so Myra has no reason to revisit it.
            if (!value)
                InvalidateMeasure();
        }
    }

    /// <summary>
    ///     The size reported by the last measure that actually ran, replayed while
    ///     <see cref="IsLayoutFrozen" /> is set. Null until the panel has been measured once.
    /// </summary>
    private Point? _settledSize;

    /// <param name="orientation">Which way the panel stacks its children.</param>
    public FreezableStackPanel(Orientation orientation = Orientation.Vertical)
    {
        Orientation = orientation;
    }

    /// <inheritdoc />
    protected override Point InternalMeasure(Point availableSize)
    {
        if (IsLayoutFrozen && _settledSize.HasValue)
            return _settledSize.Value;

        Point measured = base.InternalMeasure(availableSize);
        _settledSize = measured;

        return measured;
    }

    /// <inheritdoc />
    protected override void InternalArrange()
    {
        // Re-arranging re-measures the content, which is the cost being avoided; the children keep
        // the bounds they already have.
        if (IsLayoutFrozen)
            return;

        base.InternalArrange();
    }
}
