namespace AnonGee.Features.Filters.Shared;

/// <summary>Where a tool looks for elements.</summary>
public enum ElementScope
{
    /// <summary>Every placed element of the model.</summary>
    WholeModel,

    /// <summary>What the active view shows.</summary>
    ActiveView,

    /// <summary>The current Revit selection.</summary>
    Selection,
}
