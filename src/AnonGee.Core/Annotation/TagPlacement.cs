using AnonGee.Core.Geometry2D;

namespace AnonGee.Core.Annotation;

/// <summary>Where a new tag's head goes relative to the element it tags.</summary>
public enum TagPosition
{
    /// <summary>On the element's centre.</summary>
    Center,

    /// <summary>Above the element, by the offset.</summary>
    Above,

    /// <summary>Below the element, by the offset.</summary>
    Below,

    /// <summary>Left of the element, by the offset.</summary>
    Left,

    /// <summary>Right of the element, by the offset.</summary>
    Right,
}

/// <summary>Pure placement rules for Tag and Annotate.</summary>
public static class TagPlacement
{
    /// <summary>Default gap between an element and its tag, in paper millimetres.</summary>
    public const double DefaultOffsetPaperMm = 4.0;

    /// <summary>Default gap between stacked tags, in paper millimetres.</summary>
    public const double DefaultGapPaperMm = 2.0;

    /// <summary>
    /// A paper distance (as printed) in model millimetres at a view scale:
    /// 5 mm on a 1:100 view is 500 mm in the model.
    /// </summary>
    /// <param name="paperMm">Distance on the sheet, in mm; not negative.</param>
    /// <param name="viewScale">The view scale's denominator (100 for 1:100); at least 1.</param>
    public static double PaperToModelMm(double paperMm, int viewScale)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(paperMm);
        ArgumentOutOfRangeException.ThrowIfLessThan(viewScale, 1);
        return paperMm * viewScale;
    }

    /// <summary>The tag head point for an element whose extent in the view is <paramref name="element"/>.</summary>
    /// <param name="element">The element's rectangle in view coordinates.</param>
    /// <param name="position">Which side the tag goes on.</param>
    /// <param name="offset">Gap from the element's edge, in the rectangle's unit; not negative.</param>
    public static Point2 HeadPoint(ViewRect element, TagPosition position, double offset)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(offset);
        var c = element.Center;
        return position switch
        {
            TagPosition.Above => new Point2(c.X, element.MaxV + offset),
            TagPosition.Below => new Point2(c.X, element.MinV - offset),
            TagPosition.Left => new Point2(element.MinU - offset, c.Y),
            TagPosition.Right => new Point2(element.MaxU + offset, c.Y),
            _ => c,
        };
    }
}
