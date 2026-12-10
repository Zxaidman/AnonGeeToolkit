using System.Diagnostics.CodeAnalysis;
using Autodesk.Revit.DB;

namespace AnonGee.Revit.Annotation;

/// <summary>Which views can take annotation that tools place.</summary>
public static class ViewCapabilities
{
    private static readonly ViewType[] Annotatable =
    [
        ViewType.FloorPlan, ViewType.CeilingPlan, ViewType.EngineeringPlan, ViewType.AreaPlan,
        ViewType.Section, ViewType.Elevation, ViewType.Detail,
    ];

    /// <summary>
    /// True for plans, sections, elevations and detail views: the views where dimensions and
    /// tags are placed in 2D. Schedules, sheets, legends, 3D and rendering views are not.
    /// </summary>
    public static bool CanAnnotate([NotNullWhen(true)] View? view) =>
        view is { IsTemplate: false } && Array.IndexOf(Annotatable, view.ViewType) >= 0;

    /// <summary>The message tools show when <see cref="CanAnnotate"/> is false.</summary>
    public const string NotAnnotatableMessage =
        "This view type can't hold dimensions or tags.\nOpen a plan, elevation or section and try again.";
}
