using AnonGee.Core.Geometry2D;
using Segment2 = AnonGee.Core.Structural.Segment2;
using System.Globalization;
using AnonGee.Core.Structural;
using AnonGee.Core.Units;
using Autodesk.Revit.DB;
using RevitException = Autodesk.Revit.Exceptions.ApplicationException;

namespace AnonGee.Features.Modeling.Shared.Builders;

/// <summary>A level as the planners see it: name, element, elevation in mm.</summary>
/// <param name="Name">Level name.</param>
/// <param name="Id">Element id.</param>
/// <param name="ElevationMm">Elevation above the internal origin, mm.</param>
public sealed record ModelLevel(string Name, ElementId Id, double ElevationMm);

/// <summary>
/// Reads the model's levels and grids, and turns names into ids and grid pairs into points.
/// Reads only.
/// </summary>
/// <remarks>
/// Ported from <c>structural/levels.py</c> and <c>structural/grids.py</c>. The matching
/// (<see cref="NameMatcher"/>) and crossing arithmetic (<see cref="GridGeometry"/>) are in Core.
/// A curved grid is refused by name rather than approximated.
/// </remarks>
public static class ModelDatum
{
    /// <summary>Every level, lowest first.</summary>
    public static IReadOnlyList<ModelLevel> Levels(Document document)
    {
        ArgumentNullException.ThrowIfNull(document);
        return new FilteredElementCollector(document).OfClass(typeof(Level)).Cast<Level>()
            .Select(l => new ModelLevel(l.Name, l.Id, Length.FeetToMm(l.Elevation)))
            .OrderBy(l => l.ElevationMm)
            .ToList();
    }

    /// <summary>
    /// Schedule level names resolved to level ids, with notes on anything that was not an exact
    /// match and the names that could not be matched. <paramref name="overrides"/> is the
    /// workbook's LEVELS sheet (schedule name → model name).
    /// </summary>
    public static (IReadOnlyDictionary<string, ElementId> Ids, IReadOnlyList<string> Notes, IReadOnlyList<string> Missing) BuildLevelMap(
        Document document, IEnumerable<string> wantedNames, IReadOnlyList<KeyValuePair<string, string>>? overrides = null)
    {
        var byName = new Dictionary<string, ElementId>(StringComparer.Ordinal);
        foreach (var level in Levels(document))
        {
            byName.TryAdd(level.Name, level.Id);
        }

        var map = NameMatcher.BuildMap(byName.Keys.ToList(), wantedNames.ToList(), overrides);
        var ids = map.Resolved.ToDictionary(p => p.Key, p => byName[p.Value], StringComparer.Ordinal);
        return (ids, map.Notes, map.Missing);
    }

    /// <summary>Every grid by name (the last one wins on a duplicate name).</summary>
    public static IReadOnlyDictionary<string, Grid> Grids(Document document)
    {
        ArgumentNullException.ThrowIfNull(document);
        var found = new Dictionary<string, Grid>(StringComparer.Ordinal);
        foreach (var grid in new FilteredElementCollector(document).OfClass(typeof(Grid)).Cast<Grid>())
        {
            found[grid.Name] = grid;
        }

        return found;
    }

    /// <summary>A grid's line in plan, mm, or null when it is not straight.</summary>
    public static Segment2? SegmentMm(Grid grid)
    {
        ArgumentNullException.ThrowIfNull(grid);
        if (grid.Curve is not Line line)
        {
            return null;
        }

        var start = line.GetEndPoint(0);
        var end = line.GetEndPoint(1);
        return new Segment2(new Point2(Length.FeetToMm(start.X), Length.FeetToMm(start.Y)), new Point2(Length.FeetToMm(end.X), Length.FeetToMm(end.Y)));
    }

    /// <summary>Where two named grids cross, in mm, or null with a note saying why not.</summary>
    public static (Point2? Point, string? Note) IntersectionMm(IReadOnlyDictionary<string, Grid> grids, string nameX, string nameY)
    {
        ArgumentNullException.ThrowIfNull(grids);
        var first = grids.GetValueOrDefault(nameX);
        var second = grids.GetValueOrDefault(nameY);
        if (first is null || second is null)
        {
            var absent = new[] { (nameX, first), (nameY, second) }.Where(p => p.Item2 is null).Select(p => $"'{p.Item1}'");
            return (null, $"no grid named {string.Join(" or ", absent)}");
        }

        if (SegmentMm(first) is not { } one || SegmentMm(second) is not { } two)
        {
            return (null, $"grid '{nameX}' or '{nameY}' is not a straight line, which this release cannot cross");
        }

        return GridGeometry.Cross(one, two);
    }

    /// <summary>
    /// What the survey point reads where the project base point reads zero (project Z minus
    /// survey Z, mm), or null with why not. Null is a real answer: a row measured from the
    /// survey point is then reported rather than built somewhere approximate.
    /// </summary>
    public static (double? OffsetMm, string Note) SurveyOffsetMm(Document document)
    {
        ArgumentNullException.ThrowIfNull(document);
        var project = BasePoint.GetProjectBasePoint(document);
        var survey = BasePoint.GetSurveyPoint(document);
        if (project is null || survey is null)
        {
            return (null, "this model has no project base point or survey point");
        }

        var offset = Length.FeetToMm(project.Position.Z) - Length.FeetToMm(survey.Position.Z);
        return (offset, $"survey point is {ScheduleText.G(offset)} mm below the project base point");
    }

    /// <summary>
    /// Moves the survey point so it reads <paramref name="wantedMm"/> where the project base point
    /// reads zero. Re-coordinates the whole project, so only call it when the workbook asks.
    /// Unpins and re-pins as found (a pinned point ignores the change). Requires a transaction.
    /// </summary>
    public static (bool Moved, string Note) SetSurveyOffsetMm(Document document, double wantedMm)
    {
        ArgumentNullException.ThrowIfNull(document);
        var (current, _) = SurveyOffsetMm(document);
        if (current is { } now && Math.Abs(now - wantedMm) < 0.5)
        {
            return (false, $"the survey point is already {ScheduleText.G(wantedMm)} mm");
        }

        var project = BasePoint.GetProjectBasePoint(document);
        var survey = BasePoint.GetSurveyPoint(document);
        if (project is null || survey is null)
        {
            return (false, "this model has no project base point or survey point");
        }

        var wasPinned = survey.Pinned;
        try
        {
            if (wasPinned)
            {
                survey.Pinned = false;
            }

            var parameter = survey.get_Parameter(BuiltInParameter.BASEPOINT_ELEVATION_PARAM);
            if (parameter is null || parameter.IsReadOnly)
            {
                return (false, "the survey point's elevation cannot be written here");
            }

            parameter.Set(Length.MmToFeet(Length.FeetToMm(project.Position.Z) - wantedMm));
            return (true, string.Create(CultureInfo.InvariantCulture, $"the survey point now reads {ScheduleText.G(wantedMm)} mm where the project base point reads zero"));
        }
        catch (RevitException ex)
        {
            return (false, $"the survey point would not move: {ex.Message}");
        }
        finally
        {
            if (wasPinned)
            {
                survey.Pinned = true;
            }
        }
    }
}
