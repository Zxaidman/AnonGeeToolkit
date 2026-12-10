using AnonGee.Core.Diagnostics;
using AnonGee.Core.Geometry2D;
using AnonGee.Core.Structural;
using AnonGee.Core.Units;
using AnonGee.Revit.Documents;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Architecture;
using RevitException = Autodesk.Revit.Exceptions.ApplicationException;

namespace AnonGee.Features.Modeling.Shared.Builders;

/// <summary>Drops every warning an edit scope raises and leaves errors to fail it.</summary>
/// <remarks>
/// A stair almost always raises one (the riser height warning is routine on a sheet-driven
/// flight), and an unhandled one aborts the scope. A stair that cannot be built still fails.
/// </remarks>
public sealed class StairWarningSwallower : IFailuresPreprocessor
{
    /// <inheritdoc />
    public FailureProcessingResult PreprocessFailures(FailuresAccessor failuresAccessor)
    {
        ArgumentNullException.ThrowIfNull(failuresAccessor);
        failuresAccessor.DeleteAllWarnings();
        return FailureProcessingResult.Continue;
    }
}

/// <summary>
/// Real Revit stairs, one straight flight per call, and the stair types they use.
/// </summary>
/// <remarks>
/// <para>Ported from <c>structural/stairs.py</c> (Option A, chosen by the project owner over a
/// waist slab built from beams and floors, which lands in every framing schedule for ever).</para>
/// <para><b>The one builder that owns its transactions.</b> <c>StairsEditScope.Start</c> throws
/// if a transaction is open, and it opens one of its own. So <see cref="EnsureType"/> needs the
/// caller's transaction, but <see cref="Create"/> must be called with none open (a transaction
/// group is fine, and is what keeps a run one undo step). A run that fails on the fourth of
/// five flights therefore leaves three built; the caller reports it.</para>
/// <para>The type carries the tread, the maximum riser and the run width; the run type carries
/// the waist (structural depth), which only a monolithic run type has. The instance carries the
/// riser count, and Revit divides the rise by it exactly as <see cref="Flight.Solve"/> does.</para>
/// </remarks>
public static class StairBuilder
{
    /// <summary>Every stair type, sorted by name.</summary>
    public static IReadOnlyList<StairsType> Types(Document document)
    {
        ArgumentNullException.ThrowIfNull(document);
        return new FilteredElementCollector(document).OfClass(typeof(StairsType)).Cast<StairsType>()
            .OrderBy(t => t.Name, StringComparer.Ordinal).ToList();
    }

    /// <summary>
    /// The house-named stair type, found, or duplicated and sized. A cast-in-place type is
    /// preferred as the base, because only its run type has a waist. Requires a transaction.
    /// </summary>
    public static (ElementId? TypeId, string Note) EnsureType(
        Document document, string wanted, StairTypeSizes sizes, IDictionary<string, ElementId> cache, string? houseName = null)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(sizes);
        ArgumentNullException.ThrowIfNull(cache);
        var label = string.IsNullOrEmpty(houseName) ? wanted : houseName;
        var key = ScheduleText.Fold(label);
        if (cache.TryGetValue(key, out var cached))
        {
            return (cached, string.Empty);
        }

        var loaded = Types(document);
        if (loaded.Count == 0)
        {
            return (null, "this model has no stair type at all, so there is nothing to duplicate one from");
        }

        var (index, chosen) = TypeNaming.Choose(loaded.Select(t => new LoadedType(t.Name, t.Name, string.Empty, t.Id.Value)).ToList(), houseName, wanted);
        if (index is { } i)
        {
            cache[key] = loaded[i].Id;
            return (loaded[i].Id, chosen);
        }

        var name = TypeNaming.Sanitise(label);
        if (name.Length == 0)
        {
            name = wanted;
        }

        var baseType = loaded.FirstOrDefault(t => t.ConstructionMethod == StairsConstructionMethod.CastInPlace) ?? loaded[0];
        StairsType made;
        try
        {
            made = (StairsType)baseType.Duplicate(name);
        }
        catch (RevitException ex)
        {
            return (null, $"Revit would not create a stair type called '{name}': {ex.GetType().Name}: {TypeNaming.Shorten(ex.Message)}");
        }

        var missed = Size(document, made, sizes, name);
        cache[key] = made.Id;
        var note = $"created stair type '{name}' from '{baseType.Name}'";
        return (made.Id, missed.Count > 0 ? $"{note}, but could not set {string.Join(", ", missed)} on it" : note);
    }

    /// <summary>
    /// Builds one straight flight as a real <see cref="Stairs"/>: <paramref name="startMm"/> is
    /// where it leaves the base level and it climbs along <paramref name="direction"/> for the
    /// flight's run. Must be called with NO transaction open. Throws when Revit refuses; the
    /// scope is cancelled first.
    /// </summary>
    public static Stairs Create(
        Document document, Point2 startMm, Point2 direction, Level baseLevel, Level topLevel, Flight flight, ElementId? typeId, string mark = "")
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(baseLevel);
        ArgumentNullException.ThrowIfNull(topLevel);
        ArgumentNullException.ThrowIfNull(flight);
        using var scope = new StairsEditScope(document, $"AnonGee stair {mark}".Trim());
        var stairsId = scope.Start(baseLevel.Id, topLevel.Id);
        try
        {
            document.Change($"AnonGee stair run {mark}".Trim(), () =>
            {
                var stairs = (Stairs)document.GetElement(stairsId);
                if (typeId is not null && typeId != ElementId.InvalidElementId)
                {
                    try
                    {
                        stairs.ChangeTypeId(typeId);
                    }
                    catch (RevitException ex)
                    {
                        FileLog.Info($"Stair {mark}: type not applied: {ex.Message}");
                    }
                }

                stairs.DesiredRisersNumber = flight.Risers;
                var bottom = new XYZ(Length.MmToFeet(startMm.X), Length.MmToFeet(startMm.Y), baseLevel.Elevation);
                var head = new XYZ(
                    Length.MmToFeet(startMm.X + (direction.X * flight.RunMm)),
                    Length.MmToFeet(startMm.Y + (direction.Y * flight.RunMm)),
                    baseLevel.Elevation);
                var run = StairsRun.CreateStraightRun(document, stairsId, Line.CreateBound(bottom, head), StairsRunJustification.Center);
                try
                {
                    run.ActualRunWidth = Length.MmToFeet(flight.WidthMm);
                }
                catch (RevitException ex)
                {
                    FileLog.Info($"Stair {mark}: run width not set: {ex.Message}");
                }

                if (mark.Length > 0)
                {
                    Parameters.Set(stairs, BuiltInParameter.ALL_MODEL_MARK, mark);
                }
            });
        }
        catch
        {
            if (scope.IsActive)
            {
                scope.Cancel();
            }

            throw;
        }

        scope.Commit(new StairWarningSwallower());
        return (Stairs)document.GetElement(stairsId);
    }

    /// <summary>The stairs already there, keyed on the midpoint of the first run's path.</summary>
    public static IReadOnlyList<ExistingPlacement> Placed(Document document)
    {
        ArgumentNullException.ThrowIfNull(document);
        var found = new List<ExistingPlacement>();
        foreach (var stairs in new FilteredElementCollector(document).OfClass(typeof(Stairs)).WhereElementIsNotElementType().Cast<Stairs>())
        {
            if (Midpoint(document, stairs) is not { } point)
            {
                continue;
            }

            found.Add(new ExistingPlacement(
                stairs.Id.Value, point,
                Parameters.LevelName(document, stairs, BuiltInParameter.STAIRS_BASE_LEVEL_PARAM, BuiltInParameter.STAIRS_BASE_LEVEL),
                Parameters.TypeName(document, stairs)));
        }

        return found;
    }

    /// <summary>Changes a placed stair's type. True when it took. Requires a transaction.</summary>
    public static bool SetType(Element stairs, ElementId typeId)
    {
        ArgumentNullException.ThrowIfNull(stairs);
        try
        {
            stairs.ChangeTypeId(typeId);
            return true;
        }
        catch (Exception ex) when (ex is RevitException or ArgumentException)
        {
            FileLog.Info($"Stair {stairs.Id.Value}: type change refused: {ex.Message}");
            return false;
        }
    }

    /// <summary>
    /// Puts the sheet's sizes on a type it just made. The waist goes on a run type duplicated for
    /// this stair type, so sizing it never changes another stair type that shared the run type.
    /// </summary>
    private static List<string> Size(Document document, StairsType type, StairTypeSizes sizes, string name)
    {
        var missed = new List<string>();
        void Try(string label, double? valueMm, Action<double> set)
        {
            if (valueMm is not > 0)
            {
                return;
            }

            try
            {
                set(Length.MmToFeet(valueMm.Value));
            }
            catch (Exception ex) when (ex is RevitException or ArgumentException)
            {
                FileLog.Info($"Stair type '{name}': {label} not set: {ex.Message}");
                missed.Add(label);
            }
        }

        Try("Riser", sizes.RiserMm, v => type.MaxRiserHeight = v);
        Try("Tread", sizes.TreadMm, v => type.MinTreadDepth = v);
        Try("Width", sizes.WidthMm, v => type.MinRunWidth = v);
        if (sizes.WaistMm is > 0)
        {
            if (document.GetElement(type.RunType) is not StairsRunType runType || !runType.IsMonolithic)
            {
                missed.Add("Waist (its run type is not monolithic - start from a Cast-In-Place stair type)");
            }
            else
            {
                Try("Waist", sizes.WaistMm, v =>
                {
                    var own = (StairsRunType)runType.Duplicate(TypeNaming.Sanitise($"{name} run"));
                    own.StructuralDepth = v;
                    type.RunType = own.Id;
                });
            }
        }

        return missed;
    }

    private static Point2? Midpoint(Document document, Stairs stairs)
    {
        foreach (var runId in stairs.GetStairsRuns())
        {
            if (document.GetElement(runId) is not StairsRun run)
            {
                continue;
            }

            foreach (var curve in run.GetStairsPath())
            {
                var a = curve.GetEndPoint(0);
                var b = curve.GetEndPoint(1);
                return new Point2(Length.FeetToMm((a.X + b.X) / 2.0), Length.FeetToMm((a.Y + b.Y) / 2.0));
            }
        }

        return null;
    }
}
