namespace AnonGee.Core.Levels;

/// <summary>The band of elevations on screen, in millimetres.</summary>
/// <param name="Low">Elevation at the bottom of the drawing area.</param>
/// <param name="High">Elevation at the top of the drawing area.</param>
public readonly record struct ElevationWindow(double Low, double High)
{
    /// <summary>High minus low.</summary>
    public double Span => High - Low;
}

/// <summary>
/// The level-stack drawing's camera: zoom, pan, and elevation-to-pixel mapping.
/// </summary>
/// <remarks>
/// Ported from AutoLevel's <c>stackview.py</c>. Kept apart from the drawing code because it is
/// pure arithmetic with a property worth pinning down: zooming with the wheel must leave the
/// elevation under the cursor exactly under the cursor. Screen y grows downward and elevation
/// grows upward, so every mapping inverts. Zoom 1 means "the whole stack fits"; there is no
/// zooming out past it, and panning is clamped so the view never leaves the building.
/// </remarks>
public sealed class StackCamera
{
    /// <summary>Pixels above the highest level.</summary>
    public const double TopPad = 16.0;

    /// <summary>Pixels below the lowest level.</summary>
    public const double BottomPad = 20.0;

    /// <summary>Closer than this many pixels and a level's name is dropped rather than overprinted.</summary>
    public const double LabelGap = 13.0;

    /// <summary>How near a click (in pixels) counts as "on that level".</summary>
    public const double HitTolerance = 6.0;

    /// <summary>Whole stack in view.</summary>
    public const double ZoomMin = 1.0;

    /// <summary>Deepest zoom.</summary>
    public const double ZoomMax = 60.0;

    /// <summary>Zoom factor per wheel notch or button press.</summary>
    public const double ZoomStep = 1.4;

    /// <summary>What a lone level (or several at one elevation) is drawn against, above and below.</summary>
    public const double EmptyMarginMm = 1000.0;

    /// <summary>Current zoom, <see cref="ZoomMin"/> to <see cref="ZoomMax"/>.</summary>
    public double Zoom { get; set; } = ZoomMin;

    /// <summary>Elevation at the centre of the view; null centres it on the whole stack.</summary>
    public double? CenterMm { get; set; }

    /// <summary>Back to the whole stack in one screen.</summary>
    public void Fit()
    {
        Zoom = ZoomMin;
        CenterMm = null;
    }

    /// <summary>(lowest, highest), with a margin when there is nothing to span; null for no levels.</summary>
    public static ElevationWindow? Bounds(IEnumerable<double>? elevations)
    {
        var values = (elevations ?? []).ToList();
        if (values.Count == 0)
        {
            return null;
        }

        double low = values.Min(), high = values.Max();
        return high - low < 1.0
            ? new ElevationWindow(low - EmptyMarginMm, high + EmptyMarginMm)
            : new ElevationWindow(low, high);
    }

    /// <summary>
    /// The band on screen, clamping the centre into the stack. Also settles <see cref="CenterMm"/>
    /// so a later pan starts from a real number.
    /// </summary>
    public ElevationWindow? Window(IEnumerable<double>? elevations)
    {
        if (Bounds(elevations) is not { } bounds)
        {
            return null;
        }

        var half = bounds.Span / Zoom / 2.0;
        var center = CenterMm ?? ((bounds.Low + bounds.High) / 2.0);
        center = bounds.Low + half >= bounds.High - half
            ? (bounds.Low + bounds.High) / 2.0 // Nothing to pan at this zoom.
            : Math.Clamp(center, bounds.Low + half, bounds.High - half);
        CenterMm = center;
        return new ElevationWindow(center - half, center + half);
    }

    /// <summary>Screen y of <paramref name="elevation"/>.</summary>
    /// <param name="elevation">Millimetres.</param>
    /// <param name="window">What is on screen.</param>
    /// <param name="usable">Drawing height in pixels, without the pads.</param>
    public static double YAt(double elevation, ElevationWindow window, double usable)
    {
        if (window.Span <= 0 || usable <= 0)
        {
            return TopPad + (Math.Max(usable, 0.0) / 2.0);
        }

        return TopPad + ((window.High - elevation) / window.Span * usable);
    }

    /// <summary>Elevation drawn at screen <paramref name="y"/>.</summary>
    public static double ElevationAt(double y, ElevationWindow window, double usable) =>
        usable <= 0 ? window.Low : window.High - ((y - TopPad) / usable * window.Span);

    /// <summary>Millimetres per screen pixel.</summary>
    public static double MmPerPixel(ElevationWindow window, double usable) => usable <= 0 ? 0.0 : window.Span / usable;

    /// <summary>
    /// Zooms by <paramref name="factor"/>, pinning the elevation under screen <paramref name="y"/> where it is.
    /// </summary>
    /// <returns>True when the zoom changed (at the limits it does not, and a redraw can be skipped).</returns>
    public bool ZoomAbout(double y, double factor, IReadOnlyCollection<double> elevations, double usable)
    {
        var target = Math.Clamp(Zoom * factor, ZoomMin, ZoomMax);
        if (Math.Abs(target - Zoom) < 1e-9)
        {
            return false;
        }

        var window = Window(elevations);
        var bounds = Bounds(elevations);
        if (window is not { } current || bounds is not { } all || usable <= 0)
        {
            Zoom = target;
            return true;
        }

        var anchor = ElevationAt(y, current, usable);
        var fraction = current.High > current.Low ? (current.High - anchor) / current.Span : 0.5;
        var span = all.Span / target;
        Zoom = target;

        // Put the anchor back at the same fraction of the new window.
        CenterMm = anchor + (fraction * span) - (span / 2.0);
        return true;
    }

    /// <summary>Drags the view by <paramref name="pixels"/>, so the drawing follows the hand.</summary>
    /// <param name="pixels">Screen distance moved (down is positive).</param>
    /// <param name="window">The window when the drag started.</param>
    /// <param name="usable">Drawing height in pixels.</param>
    /// <param name="startCenter">Centre when the drag started; defaults to the current centre.</param>
    public double PanPixels(double pixels, ElevationWindow window, double usable, double? startCenter = null)
    {
        var start = startCenter ?? CenterMm ?? ((window.Low + window.High) / 2.0);
        CenterMm = start + (pixels * MmPerPixel(window, usable));
        return CenterMm.Value;
    }

    /// <summary>Shifts the view by a fraction of what is on screen (Shift+wheel).</summary>
    public double Nudge(double fraction, ElevationWindow window)
    {
        CenterMm = (CenterMm ?? ((window.Low + window.High) / 2.0)) + (window.Span * fraction);
        return CenterMm.Value;
    }

    /// <summary>Is a level at screen <paramref name="y"/> worth drawing at all?</summary>
    public static bool Visible(double y, double height, double margin = 20.0) => y >= -margin && y <= height + margin;

    /// <summary>
    /// The entry drawn closest to <paramref name="y"/>, or default when the click missed. Hits are
    /// recorded while drawing, so hit-testing matches exactly what is on screen.
    /// </summary>
    public static T? Nearest<T>(IEnumerable<(T Item, double Y)>? hits, double y, double tolerance = HitTolerance)
        where T : class
    {
        T? best = null;
        var bestGap = double.MaxValue;
        foreach (var (item, rowY) in hits ?? [])
        {
            var gap = Math.Abs(rowY - y);
            if (gap <= tolerance && gap < bestGap)
            {
                best = item;
                bestGap = gap;
            }
        }

        return best;
    }

    /// <summary>Rounds a dragged elevation to the snap step (half to even). Step 0 means no rounding.</summary>
    public static double Snap(double value, double step) => step <= 0 ? value : Math.Round(value / step) * step;
}
