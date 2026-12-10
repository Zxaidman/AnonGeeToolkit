using AnonGee.Core.DistanceRounding;
using AnonGee.Core.Geometry2D;
using AnonGee.Revit.Documents;

namespace AnonGee.Features.Structural.RoundElementDist;

/// <summary>An element of the checked selection.</summary>
/// <param name="Id">Element id.</param>
/// <param name="Category">Category name.</param>
/// <param name="Normals">Directions it can be measured along.</param>
public sealed record CheckedElement(long Id, string Category, IReadOnlyList<Point2> Normals);

/// <summary>The selection to check and the model it came from.</summary>
/// <param name="Document">The model.</param>
/// <param name="Elements">Selected elements, in selection order.</param>
/// <param name="Clusters">Join clusters among them.</param>
public sealed record DistanceSelection(DocumentKey Document, IReadOnlyList<CheckedElement> Elements, JoinClusters Clusters)
{
    /// <summary>The elements as the direction grouper needs them.</summary>
    public IReadOnlyList<DirectedElement> Directed => Elements.Select(e => new DirectedElement(e.Id, e.Normals)).ToList();
}

/// <summary>The datum one group was measured from.</summary>
/// <param name="ElementId">The datum element, or null for a picked point.</param>
/// <param name="Description">"Walls (id 123)" or "picked point".</param>
/// <param name="X">Datum point X (where a dimension line starts), ft.</param>
/// <param name="Y">Datum point Y, ft.</param>
/// <param name="Z">Datum point Z, ft.</param>
/// <param name="NotParallel">True when the datum element is not parallel to the group.</param>
public sealed record GroupDatum(long? ElementId, string Description, double X, double Y, double Z, bool NotParallel);

/// <summary>One direction group measured from its datum.</summary>
/// <param name="Group">The group.</param>
/// <param name="Datum">Its datum.</param>
/// <param name="Rows">One row per member except the datum itself; <see cref="DistanceRow.Group"/> is filled in by the caller.</param>
public sealed record GroupMeasurement(DirectionGroup Group, GroupDatum Datum, IReadOnlyList<DistanceRow> Rows);

/// <summary>What applying the approved fixes did.</summary>
/// <param name="Moved">Elements moved.</param>
/// <param name="SetsMoved">Joined sets moved rigidly.</param>
/// <param name="Dimensions">Dimensions placed.</param>
/// <param name="ViewIsPlan">False when dimensions were asked for but the active view is not a plan.</param>
/// <param name="Failures">Moves Revit refused.</param>
public sealed record CorrectionResult(int Moved, int SetsMoved, int Dimensions, bool ViewIsPlan, IReadOnlyList<string> Failures);

/// <summary>
/// Model access for Round Element Distance. The window's view model uses only this interface,
/// so it never touches the Revit API and can be tested with a fake.
/// </summary>
public interface IElementDistanceService
{
    /// <summary>The current selection, or asks the user to pick elements to check.</summary>
    /// <returns>Null when the user cancelled the pick.</returns>
    Task<DistanceSelection?> SelectAsync();

    /// <summary>Asks the user for the group's datum (element or point) and measures every member from it.</summary>
    /// <returns>Null when the user pressed Esc or the datum has no geometry; the group is then skipped.</returns>
    /// <exception cref="ModelChangedException">The active model is not <see cref="DistanceSelection.Document"/>.</exception>
    Task<GroupMeasurement?> MeasureAsync(DistanceSelection selection, DirectionGroup group, DistanceRoundingSettings settings);

    /// <summary>Applies <paramref name="actions"/> in one transaction, then places dimensions if asked.</summary>
    /// <exception cref="ModelChangedException">The active model is not <paramref name="document"/>.</exception>
    Task<CorrectionResult> ApplyAsync(DocumentKey document, IReadOnlyList<CorrectionAction> actions, IReadOnlyList<GroupMeasurement> groups, bool placeDimensions);
}
