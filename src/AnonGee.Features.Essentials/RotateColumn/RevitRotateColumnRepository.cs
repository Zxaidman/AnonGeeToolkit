using AnonGee.Core.Columns;
using AnonGee.Core.Grids;
using AnonGee.Core.Results;
using AnonGee.Core.Text;
using AnonGee.Core.Units;
using AnonGee.Revit.Bulk;
using AnonGee.Revit.Documents;
using AnonGee.Revit.Elements;
using AnonGee.Revit.Threading;
using Autodesk.Revit.DB;

namespace AnonGee.Features.Essentials.RotateColumn;

/// <summary>Revit implementation of <see cref="IRotateColumnRepository"/>.</summary>
/// <remarks>
/// A vertical column's rotation is its location point's; a slanted column's is read from its
/// hand direction and it turns about the vertical through the middle of its location curve.
/// A column Revit refuses to rotate (pinned, in a group, constrained) is skipped and counted.
/// </remarks>
public sealed class RevitRotateColumnRepository(IRevitDispatcher revit) : IRotateColumnRepository
{
    /// <summary>The Undo name's tool part.</summary>
    public const string Tool = "Rotate Column";

    /// <summary>A column this close to a grid (500 mm) is "on" it for the grid mark.</summary>
    private static readonly double GridTolerance = Length.MmToFeet(500);

    private readonly IRevitDispatcher _revit = revit ?? throw new ArgumentNullException(nameof(revit));

    /// <inheritdoc />
    public Task<RotateColumnLoad> LoadAsync() => _revit.RunAsync(app =>
    {
        var doc = app.RequireActiveDocument();
        var grids = StraightGrids(doc);
        var levels = new FilteredElementCollector(doc).OfClass(typeof(Level)).Cast<Level>()
            .ToDictionary(l => l.Id.Value, l => (l.Name, l.Elevation));

        var rows = new List<(NamedItem Item, double Elevation)>();
        var states = new Dictionary<long, ColumnState>();
        foreach (var column in new FilteredElementCollector(doc)
                     .WherePasses(new ElementMulticategoryFilter(CategoryExtensions.Columns))
                     .WhereElementIsNotElementType()
                     .OfType<FamilyInstance>())
        {
            var id = column.Id.Value;
            var origin = OriginOf(column);
            var state = new ColumnState(id, origin?.X, origin?.Y, Angle.NormalizeDegrees(Angle.RadiansToDegrees(RotationOf(column))));
            states[id] = state;

            var level = levels.TryGetValue(LevelOf(column).Value, out var l) ? l : (Name: string.Empty, Elevation: double.MaxValue);
            var mark = origin is null ? string.Empty : GridMarks.At(origin.X, origin.Y, grids, GridTolerance);
            var detail = string.Join(" · ", new[] { level.Name, mark }.Where(s => s.Length > 0));
            rows.Add((new NamedItem(id, Label(column), detail), level.Elevation));
        }

        var items = rows
            .OrderBy(r => r.Elevation)
            .ThenBy(r => r.Item.Detail, NaturalComparer.Instance)
            .ThenBy(r => r.Item.Name, NaturalComparer.Instance)
            .Select(r => r.Item)
            .ToList();
        var selected = app.ActiveUIDocument.Selection.GetElementIds().Select(i => i.Value).Where(states.ContainsKey).ToHashSet();
        return new RotateColumnLoad(DocumentKey.Of(doc), items, states, selected);
    });

    /// <inheritdoc />
    public Task<OperationSummary> ApplyAsync(DocumentKey document, IReadOnlyCollection<ColumnTurn> turns)
    {
        ArgumentNullException.ThrowIfNull(turns);
        return _revit.RunAsync(app =>
        {
            var doc = app.RequireDocument(document);
            return BulkBatch.Run(doc, Tool, batch =>
            {
                foreach (var turn in turns.Where(t => !t.IsUnchanged))
                {
                    var what = $"Column {turn.Id}";
                    if (doc.GetElement(new ElementId(turn.Id)) is not FamilyInstance column || OriginOf(column) is not { } origin)
                    {
                        batch.Skip(what, "column gone or has no location");
                        continue;
                    }

                    batch.Try(what, () =>
                    {
                        var axis = Line.CreateBound(origin, origin + XYZ.BasisZ);
                        ElementTransformUtils.RotateElement(doc, column.Id, axis, Angle.DegreesToRadians(turn.TurnDegrees));
                        return true;
                    });
                }
            }).Summary;
        });
    }

    /// <summary>The insertion point, or the middle of the location curve when slanted.</summary>
    private static XYZ? OriginOf(Element element) => element.Location switch
    {
        LocationPoint point => point.Point,
        LocationCurve curve => curve.Curve.Evaluate(0.5, true),
        _ => null,
    };

    /// <summary>Rotation about Z, radians.</summary>
    private static double RotationOf(FamilyInstance column) => column.Location switch
    {
        LocationPoint point => point.Rotation,
        _ => Math.Atan2(column.HandOrientation.Y, column.HandOrientation.X),
    };

    private static ElementId LevelOf(FamilyInstance column) =>
        column.LevelId != ElementId.InvalidElementId
            ? column.LevelId
            : column.get_Parameter(BuiltInParameter.FAMILY_BASE_LEVEL_PARAM)?.AsElementId() ?? ElementId.InvalidElementId;

    private static string Label(FamilyInstance column)
    {
        var name = $"{column.Symbol.FamilyName}: {column.Name}";
        var mark = column.get_Parameter(BuiltInParameter.ALL_MODEL_MARK)?.AsString();
        return string.IsNullOrWhiteSpace(mark) ? name : $"{name} · {mark}";
    }

    private static List<GridLine2D> StraightGrids(Document doc) =>
        new FilteredElementCollector(doc).OfClass(typeof(Grid)).Cast<Grid>()
            .Where(g => g.Curve is Line)
            .Select(g =>
            {
                var a = g.Curve.GetEndPoint(0);
                var b = g.Curve.GetEndPoint(1);
                return new GridLine2D(g.Name, a.X, a.Y, b.X, b.Y);
            })
            .ToList();
}
