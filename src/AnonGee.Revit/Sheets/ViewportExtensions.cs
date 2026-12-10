using AnonGee.Core.Geometry2D;
using Autodesk.Revit.DB;

namespace AnonGee.Revit.Sheets;

/// <summary>Placing views on sheets and reading where they sit, for viewports and schedules alike.</summary>
public static class ViewportExtensions
{
    /// <summary>
    /// Puts <paramref name="view"/> on <paramref name="sheet"/> with its centre (viewports) or
    /// top-left corner (schedules) at <paramref name="point"/>.
    /// </summary>
    /// <returns>The new <see cref="Viewport"/> or <see cref="ScheduleSheetInstance"/>.</returns>
    /// <exception cref="System.InvalidOperationException">Revit does not allow this view on this sheet.</exception>
    public static Element Place(this ViewSheet sheet, View view, XYZ point)
    {
        ArgumentNullException.ThrowIfNull(sheet);
        ArgumentNullException.ThrowIfNull(view);
        ArgumentNullException.ThrowIfNull(point);
        var document = sheet.Document;
        if (view is ViewSchedule schedule)
        {
            return ScheduleSheetInstance.Create(document, sheet.Id, schedule.Id, point);
        }

        if (!Viewport.CanAddViewToSheet(document, sheet.Id, view.Id))
        {
            throw new InvalidOperationException($"{view.Name} cannot go on this sheet (it is on another sheet, a template, or empty).");
        }

        return Viewport.Create(document, sheet.Id, view.Id, point);
    }

    /// <summary>The box a placed view takes up on <paramref name="sheet"/>.</summary>
    public static Rect2 BoxOn(this Element placed, ViewSheet sheet)
    {
        ArgumentNullException.ThrowIfNull(placed);
        ArgumentNullException.ThrowIfNull(sheet);
        if (placed is Viewport viewport)
        {
            var outline = viewport.GetBoxOutline();
            return new Rect2(outline.MinimumPoint.X, outline.MinimumPoint.Y, outline.MaximumPoint.X, outline.MaximumPoint.Y);
        }

        var box = placed.get_BoundingBox(sheet)
            ?? throw new InvalidOperationException("The placed view has no extents yet. Regenerate the document first.");
        return new Rect2(box.Min.X, box.Min.Y, box.Max.X, box.Max.Y);
    }

    /// <summary>Moves a viewport or schedule on its sheet by <paramref name="offset"/> (sheet feet).</summary>
    public static void MoveOnSheet(this Element placed, Point2 offset)
    {
        ArgumentNullException.ThrowIfNull(placed);
        ElementTransformUtils.MoveElement(placed.Document, placed.Id, new XYZ(offset.X, offset.Y, 0));
    }

    /// <summary>
    /// Where the model origin (0, 0, 0) falls on the sheet. Plans, sections, elevations and details
    /// of the same scale whose origins line up show grids at the same place on every sheet.
    /// </summary>
    /// <returns>Null for views without a model projection (legends, drafting views, schedules).</returns>
    public static Point2? ModelOriginOnSheet(this Viewport viewport)
    {
        ArgumentNullException.ThrowIfNull(viewport);
        if (viewport.Document.GetElement(viewport.ViewId) is not View view
            || view.ViewType is ViewType.Legend or ViewType.DraftingView or ViewType.ThreeD or ViewType.Rendering)
        {
            return null;
        }

        try
        {
            var transforms = view.GetModelToProjectionTransforms();
            if (transforms.Count == 0)
            {
                return null;
            }

            // A view split by its crop region has one transform per piece; the first covers the
            // main piece, which is what people line up.
            var projected = transforms[0].GetModelToProjectionTransform().OfPoint(XYZ.Zero);
            var onSheet = viewport.GetProjectionToSheetTransform().OfPoint(projected);
            return new Point2(onSheet.X, onSheet.Y);
        }
        catch (Autodesk.Revit.Exceptions.InvalidOperationException)
        {
            return null; // The view type does not support projection transforms.
        }
    }
}
