using AnonGee.Core.Geometry2D;
using System.Globalization;
using AnonGee.Core.Diagnostics;
using AnonGee.Core.DistanceRounding;
using AnonGee.Core.Units;
using AnonGee.Revit.Documents;
using AnonGee.Revit.Elements;
using AnonGee.Revit.Selection;
using AnonGee.Revit.Threading;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using Autodesk.Revit.UI.Selection;

namespace AnonGee.Features.Structural.RoundElementDist;

/// <summary>Revit implementation of <see cref="IElementDistanceService"/>; every call goes through the dispatcher.</summary>
/// <remarks>Ported from RoundElementDist 1.1.0. The moves are one transaction, "AnonGee · Round Element Distance".</remarks>
public sealed class RevitElementDistanceService : IElementDistanceService
{
    private const string TransactionName = "AnonGee · Round Element Distance";

    private readonly IRevitDispatcher _revit;

    /// <summary>Creates the service.</summary>
    public RevitElementDistanceService(IRevitDispatcher revit) =>
        _revit = revit ?? throw new ArgumentNullException(nameof(revit));

    /// <inheritdoc />
    public Task<DistanceSelection?> SelectAsync() =>
        _revit.RunAsync(app =>
        {
            var uiDocument = app.ActiveUIDocument ?? throw new InvalidOperationException("Open a model first.");
            var document = uiDocument.Document;
            IReadOnlyList<Element> elements;
            try
            {
                elements = uiDocument.SelectedOrPick(_ => true, "Select the elements to CHECK, then Finish");
            }
            catch (Autodesk.Revit.Exceptions.OperationCanceledException)
            {
                return null;
            }

            if (elements.Count == 0)
            {
                return null;
            }

            var byId = elements.GroupBy(e => e.Id.Value).Select(g => g.First()).ToList();
            var neighbours = byId.ToDictionary(e => e.Id.Value, JoinedNeighboursSafe);
            var clusters = JoinClusters.Build(byId.Select(e => e.Id.Value).ToList(), id => neighbours[id]);
            var checkedElements = byId.Select(e => new CheckedElement(e.Id.Value, e.CategoryName(), NormalsSafe(e))).ToList();
            return new DistanceSelection(DocumentKey.Of(document), checkedElements, clusters);
        });

    /// <inheritdoc />
    public Task<GroupMeasurement?> MeasureAsync(DistanceSelection selection, DirectionGroup group, DistanceRoundingSettings settings)
    {
        ArgumentNullException.ThrowIfNull(selection);
        ArgumentNullException.ThrowIfNull(group);
        ArgumentNullException.ThrowIfNull(settings);
        return _revit.RunAsync(app =>
        {
            var document = app.RequireDocument(selection.Document);
            var uiDocument = app.ActiveUIDocument;
            var axis = new XYZ(group.Axis.X, group.Axis.Y, 0);

            Element? datumElement = null;
            XYZ datumPoint;
            AxisSpan datumSpan;
            try
            {
                if (settings.Datum == DatumKind.Point)
                {
                    datumPoint = uiDocument.Selection.PickPoint($"Group {group.Label} - pick the CORRECT point");
                    datumSpan = AxisSpan.At(datumPoint.DotProduct(axis));
                }
                else
                {
                    var reference = uiDocument.Selection.PickObject(ObjectType.Element, $"Group {group.Label} - pick the CORRECT element");
                    datumElement = document.GetElement(reference);
                    if (datumElement is null || ElementMeasure.Span(datumElement, axis) is not { } span)
                    {
                        return null;
                    }

                    datumSpan = span;
                    datumPoint = ElementMeasure.Point(datumElement);
                }
            }
            catch (Autodesk.Revit.Exceptions.OperationCanceledException)
            {
                return null; // Esc skips this group, as in the pyRevit tool.
            }

            var notParallel = datumElement is not null
                && !DirectionGrouper.IsAligned(ElementMeasure.Normals(datumElement), group.Angle, settings.AngleToleranceDegrees);
            var datum = new GroupDatum(
                datumElement?.Id.Value,
                datumElement is null ? "picked point" : string.Create(CultureInfo.InvariantCulture, $"{datumElement.CategoryName()} (id {datumElement.Id.Value})"),
                datumPoint.X,
                datumPoint.Y,
                datumPoint.Z,
                notParallel);

            var rows = new List<DistanceRow>();
            foreach (var id in group.MemberIds)
            {
                if (id == datumElement?.Id.Value)
                {
                    continue;
                }

                var cluster = selection.Clusters.ClusterOf(id);
                var element = document.GetElement(new ElementId(id));
                if (element is null)
                {
                    rows.Add(DistanceCheck.Skip(id, "?", 0, cluster, "deleted"));
                    continue;
                }

                var category = element.CategoryName();
                if (ElementMeasure.SkipReason(element) is { } reason)
                {
                    rows.Add(DistanceCheck.Skip(id, category, 0, cluster, reason));
                    continue;
                }

                var span = SpanSafe(element, axis);
                rows.Add(span is null
                    ? DistanceCheck.Skip(id, category, 0, cluster, "no geometry")
                    : DistanceCheck.Measure(id, category, 0, cluster, datumSpan, span.Value, settings));
            }

            return new GroupMeasurement(group, datum, rows);
        });
    }

    /// <inheritdoc />
    public Task<CorrectionResult> ApplyAsync(DocumentKey document, IReadOnlyList<CorrectionAction> actions, IReadOnlyList<GroupMeasurement> groups, bool placeDimensions)
    {
        ArgumentNullException.ThrowIfNull(actions);
        ArgumentNullException.ThrowIfNull(groups);
        return _revit.RunAsync(app =>
        {
            var doc = app.RequireDocument(document);
            var view = doc.ActiveView;
            var isPlan = view?.ViewType is ViewType.FloorPlan or ViewType.CeilingPlan or ViewType.EngineeringPlan or ViewType.AreaPlan;
            return doc.Change(TransactionName, () =>
            {
                int moved = 0, sets = 0, dimensions = 0;
                var failures = new List<string>();
                foreach (var action in actions)
                {
                    try
                    {
                        var ids = action.MemberIds.Select(i => new ElementId(i)).ToList();
                        ElementTransformUtils.MoveElements(doc, ids, new XYZ(action.Vector.X, action.Vector.Y, 0));
                        moved += ids.Count;
                        sets += action.IsSet ? 1 : 0;
                    }
                    catch (Autodesk.Revit.Exceptions.ApplicationException ex)
                    {
                        FileLog.Info($"Round Element Distance: move refused for {string.Join(",", action.MemberIds)}: {ex.Message}");
                        failures.Add($"{Shorten(action.Text)}: {ex.Message}");
                    }
                }

                if (placeDimensions && isPlan)
                {
                    foreach (var action in actions.Where(a => !a.IsSet && a.Row is not null))
                    {
                        if (PlaceDimension(doc, view!, groups[action.Row!.Group], action.Row.Id))
                        {
                            dimensions++;
                        }
                    }
                }

                return new CorrectionResult(moved, sets, dimensions, isPlan, failures);
            });
        });
    }

    /// <summary>A dimension from the datum element's centre to the moved element's, offset from the datum.</summary>
    private static bool PlaceDimension(Document document, View view, GroupMeasurement group, long targetId)
    {
        if (group.Datum.ElementId is not { } datumId
            || document.GetElement(new ElementId(datumId)) is not { } datum
            || document.GetElement(new ElementId(targetId)) is not { } target)
        {
            return false;
        }

        var axis = new XYZ(group.Group.Axis.X, group.Group.Axis.Y, 0);
        var first = ElementMeasure.CentreReference(datum, axis);
        var second = ElementMeasure.CentreReference(target, axis);
        if (first is null || second is null)
        {
            return false;
        }

        var across = new XYZ(-axis.Y, axis.X, 0).Normalize();
        var start = new XYZ(group.Datum.X, group.Datum.Y, group.Datum.Z) + (across * Length.MmToFeet(DistanceRoundingSettings.DimensionOffsetMm));
        try
        {
            using var references = new ReferenceArray();
            references.Append(first);
            references.Append(second);
            document.Create.NewDimension(view, Line.CreateBound(start, start + (axis * Length.MmToFeet(1000.0))), references);
            return true;
        }
        catch (Autodesk.Revit.Exceptions.ApplicationException ex)
        {
            FileLog.Info($"Round Element Distance: no dimension to {targetId}: {ex.Message}");
            return false;
        }
    }

    private static IEnumerable<long> JoinedNeighboursSafe(Element element)
    {
        try
        {
            return ElementMeasure.JoinedNeighbours(element).ToList();
        }
        catch (Autodesk.Revit.Exceptions.ApplicationException ex)
        {
            FileLog.Info($"Round Element Distance: joins of {element.Id.Value} unreadable: {ex.Message}");
            return [];
        }
    }

    private static IReadOnlyList<Core.Geometry2D.Point2> NormalsSafe(Element element)
    {
        try
        {
            return ElementMeasure.Normals(element);
        }
        catch (Autodesk.Revit.Exceptions.ApplicationException ex)
        {
            FileLog.Info($"Round Element Distance: direction of {element.Id.Value} unreadable, using X and Y: {ex.Message}");
            return [new(1, 0), new(0, 1)];
        }
    }

    private static AxisSpan? SpanSafe(Element element, XYZ axis)
    {
        try
        {
            return ElementMeasure.Span(element, axis);
        }
        catch (Autodesk.Revit.Exceptions.ApplicationException ex)
        {
            FileLog.Info($"Round Element Distance: geometry of {element.Id.Value} unreadable: {ex.Message}");
            return null;
        }
    }

    private static string Shorten(string text) => text.Length <= 40 ? text : text[..40];
}
