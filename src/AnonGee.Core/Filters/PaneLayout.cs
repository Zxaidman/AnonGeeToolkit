namespace AnonGee.Core.Filters;

/// <summary>
/// The shape of the Filter Views dockable pane: a strip of rule buttons across the top or
/// bottom of the drawing area, a column of them at either edge.
/// </summary>
public static class PaneLayout
{
    /// <summary>At or below this width the pane is a column whatever its height.</summary>
    public const double NarrowWidth = 420.0;

    /// <summary>A rule button across a strip never grows wider than this.</summary>
    public const double ChipMaxWidth = 220.0;

    /// <summary>How far one wheel notch scrolls.</summary>
    public const double WheelStep = 120.0;

    /// <summary>
    /// Whether the rules should stack: docked at an edge (taller than wide) or simply narrow.
    /// An unmeasured pane (zero size) keeps the strip.
    /// </summary>
    public static bool WantsVertical(double width, double height)
    {
        if (width <= 0 || height <= 0)
        {
            return false;
        }

        return width <= NarrowWidth || height > width;
    }

    /// <summary>
    /// The scroll offset after one wheel notch: wheel down (negative delta) moves on, wheel up
    /// moves back, never before the start. Used sideways in a strip, so a mouse without a
    /// horizontal wheel can still reach the last rule.
    /// </summary>
    public static double Scroll(int delta, double offset)
    {
        var moved = offset + (delta < 0 ? WheelStep : -WheelStep);
        return moved > 0 ? moved : 0.0;
    }
}
