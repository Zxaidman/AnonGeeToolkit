using AnonGee.Core.Geometry3D;
using Autodesk.Revit.DB;

namespace AnonGee.Revit.Geometry;

/// <summary>A view's drawing plane as a Core <see cref="ViewPlane"/>.</summary>
public static class ViewGeometry
{
    /// <summary>
    /// The plane of <paramref name="view"/>: its origin, screen right and screen up. Project model
    /// points with <see cref="ViewPlane.Project"/>; map back with <see cref="ViewPlane.ToModel"/>.
    /// </summary>
    public static ViewPlane PlaneOf(View view)
    {
        ArgumentNullException.ThrowIfNull(view);
        return new ViewPlane(view.Origin.ToPoint3(), view.RightDirection.ToPoint3(), view.UpDirection.ToPoint3());
    }

    /// <summary>True for a view a callout can be drawn in: plans, sections, elevations and detail views.</summary>
    public static bool CanHostCallout(View view)
    {
        ArgumentNullException.ThrowIfNull(view);
        return !view.IsTemplate && view.ViewType is ViewType.FloorPlan or ViewType.CeilingPlan or ViewType.EngineeringPlan
            or ViewType.AreaPlan or ViewType.Section or ViewType.Elevation or ViewType.Detail;
    }
}
