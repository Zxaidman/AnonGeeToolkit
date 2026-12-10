using AnonGee.Core.Diagnostics;
using AnonGee.Core.Geometry2D;
using AnonGee.Core.Inp;
using AnonGee.Core.Units;
using AnonGee.Features.Modeling.Shared.Builders;
using AnonGee.Revit.Documents;
using AnonGee.Revit.Threading;
using Autodesk.Revit.DB;
using RevitException = Autodesk.Revit.Exceptions.ApplicationException;

namespace AnonGee.Features.Modeling.Inp;

/// <summary>
/// The one creation path of BIM Generation and FramewinToBIM.
/// </summary>
/// <remarks>
/// <para>Ported from FramewinToBIM's <c>script.py</c> (the idempotent one) with BIM Generation's
/// <c>core.py</c> folded in as options. Every element carries a key in Comments: a column
/// <c>C1 @0.0m</c> on its base level, a beam <c>01 1ST LVL. B1 @4.0m</c> (also its Mark) on its
/// level, a slab <c>S1 @4.0m</c> on its level. A second run finds them by that key and updates
/// them rather than adding a second copy: a column is moved, retyped and re-topped, a beam
/// retyped, and a slab (whose outline is its geometry) deleted and drawn again.</para>
/// <para><b>One undo step.</b> Levels, then elements, then joins, each a committed transaction
/// inside one group: the joins need the elements' geometry resolved first (the fix for joins
/// that failed when everything was one transaction), and the user still undoes the whole run
/// with one Ctrl+Z. Warnings are collected and reported rather than shown one by one.</para>
/// </remarks>
public sealed class RevitInpBuildService : IInpBuildService
{
    private const double LevelToleranceMm = 1.0;

    /// <summary>BIM Generation's join test shrank the boxes slightly (-0.05 ft) so only real overlaps joined.</summary>
    private const double BimGenerationJoinTolerance = -0.05;

    private readonly IRevitDispatcher _dispatcher;

    /// <summary>Creates the service.</summary>
    public RevitInpBuildService(IRevitDispatcher dispatcher) =>
        _dispatcher = dispatcher ?? throw new ArgumentNullException(nameof(dispatcher));

    /// <inheritdoc />
    public Task<InpModelInfo> ReadModelAsync() => _dispatcher.RunAsync(app =>
    {
        var document = app.RequireActiveDocument();
        var columns = ConcreteTypes.Sections(document, BuiltInCategory.OST_StructuralColumns);
        var beams = ConcreteTypes.Sections(document, BuiltInCategory.OST_StructuralFraming);
        var floors = ConcreteTypes.Floors(document);
        var floor = ConcreteScore.PickFloor(floors, out var floorIsConcrete);
        return new InpModelInfo(
            DocumentKey.Of(document),
            document.Title,
            columns.Select(Choice).ToList(),
            beams.Select(Choice).ToList(),
            floors.Select(Choice).ToList(),
            ConcreteScore.PickSection(columns) is { } c ? Choice(c) : null,
            ConcreteScore.PickSection(beams) is { } b ? Choice(b) : null,
            floor is null ? null : Choice(floor),
            floorIsConcrete);
    });

    /// <inheritdoc />
    public Task<InpBuildResult> BuildAsync(InpBuildRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        return _dispatcher.RunAsync(app =>
        {
            var document = app.RequireDocument(request.Document);
            if (document.IsReadOnly)
            {
                throw new InvalidOperationException("This model is read-only.");
            }

            var columnBase = document.GetElement(new ElementId(request.ColumnTypeId)) as FamilySymbol
                ?? throw new InvalidOperationException("The column type is no longer in the model. Reload the window.");
            var beamBase = document.GetElement(new ElementId(request.BeamTypeId)) as FamilySymbol
                ?? throw new InvalidOperationException("The beam type is no longer in the model. Reload the window.");
            var floorBase = request.FloorTypeId is { } floorId ? document.GetElement(new ElementId(floorId)) as FloorType : null;
            var title = request.Tool == InpTool.Framewin ? "FramewinToBIM" : "BIM Generation";
            var run = new Run(document, request, columnBase, beamBase, floorBase);
            document.ChangeAsOne($"AnonGee · {title}", run.Execute);
            return run.Result();
        });
    }

    /// <inheritdoc />
    public Task<IReadOnlyList<TakeOffItem>> TakeOffAsync(DocumentKey document)
    {
        ArgumentNullException.ThrowIfNull(document);
        return _dispatcher.RunAsync(app => InpTakeOff.Read(app.RequireDocument(document)));
    }

    private static InpTypeChoice Choice(TypeFacts facts) => new(facts.Id, facts.Label);

    /// <summary>One build: its counts, notes and caches.</summary>
    private sealed class Run
    {
        private readonly Document _document;
        private readonly InpBuildRequest _request;
        private readonly FamilySymbol _columnBase;
        private readonly FamilySymbol _beamBase;
        private readonly FloorType? _floorBase;
        private readonly Dictionary<long, Level> _levels = [];
        private readonly List<string> _notes = [];
        private readonly HashSet<string> _noted = new(StringComparer.Ordinal);
        private readonly List<string> _warnings = [];
        private int _levelsCreated;
        private int _levelsRenamed;
        private InpCounts _columns = new(0, 0, 0);
        private InpCounts _beams = new(0, 0, 0);
        private InpCounts _slabs = new(0, 0, 0);
        private int _joined;
        private int _joinsFailed;

        public Run(Document document, InpBuildRequest request, FamilySymbol columnBase, FamilySymbol beamBase, FloorType? floorBase)
        {
            _document = document;
            _request = request;
            _columnBase = columnBase;
            _beamBase = beamBase;
            _floorBase = floorBase;
            _notes.AddRange(request.Plan.Notes);
        }

        private InpBuildOptions Options => _request.Options;

        public InpBuildResult Result() =>
            new(_levelsCreated, _levelsRenamed, _columns, _beams, _slabs, _joined, _joinsFailed, _notes, _warnings.Distinct(StringComparer.Ordinal).ToList());

        public int Execute()
        {
            _document.Change("Levels", Levels);
            _document.ChangeQuietly("Elements", () =>
            {
                TypeMaker.Activate(_document, _columnBase);
                TypeMaker.Activate(_document, _beamBase);
                Columns();
                Beams();
                Slabs();
                return 0;
            }, out var elementWarnings);
            _warnings.AddRange(elementWarnings);
            _document.ChangeQuietly("Joins", Joins, out var joinWarnings);
            _warnings.AddRange(joinWarnings);
            return 0;
        }

        private void Note(string? note)
        {
            if (!string.IsNullOrEmpty(note) && _noted.Add(note))
            {
                _notes.Add(note);
            }
        }

        /// <summary>A level at every elevation the file uses, found within 1 mm or created.</summary>
        private void Levels()
        {
            var existing = new FilteredElementCollector(_document).OfClass(typeof(Level)).Cast<Level>().ToList();
            foreach (var spec in _request.Plan.Levels)
            {
                if (LevelBuilder.At(existing, spec.ElevationMm, LevelToleranceMm) is { } found)
                {
                    if (Options.RenameExistingLevels && found.Name != spec.Name)
                    {
                        if (LevelBuilder.Rename(found, spec.Name) is { } refused)
                        {
                            Note($"Level at {spec.ElevationMm} mm kept the name '{found.Name}': {refused}");
                        }
                        else
                        {
                            _levelsRenamed++;
                        }
                    }

                    _levels[spec.ElevationMm] = found;
                    continue;
                }

                var (level, note) = LevelBuilder.Create(_document, spec.ElevationMm, spec.Name);
                Note(note);
                existing.Add(level);
                _levels[spec.ElevationMm] = level;
                _levelsCreated++;
            }
        }

        private Level? LevelAt(long elevationMm) =>
            _levels.TryGetValue(elevationMm, out var level) ? level : LevelBuilder.At(_levels.Values, elevationMm, LevelToleranceMm);

        private void Columns()
        {
            var existing = Keyed(new FilteredElementCollector(_document).OfCategory(BuiltInCategory.OST_StructuralColumns)
                .OfClass(typeof(FamilyInstance)).WhereElementIsNotElementType(), e => e.LevelId);
            var cache = new Dictionary<string, FamilySymbol>(StringComparer.Ordinal);
            int created = 0, updated = 0, skipped = 0;
            foreach (var spec in _request.Plan.Columns)
            {
                try
                {
                    if (LevelAt(spec.BaseMm) is not { } baseLevel || LevelAt(spec.TopMm) is not { } top)
                    {
                        Note($"Column {spec.Name}: no level at {spec.BaseMm} or {spec.TopMm} mm, so it was skipped.");
                        skipped++;
                        continue;
                    }

                    var (symbol, note) = SectionTypes.Sized(_document, BuiltInCategory.OST_StructuralColumns, _columnBase, spec.TypeName, spec.WidthMm, spec.DepthMm, cache);
                    Note(note);
                    if (existing.TryGetValue((spec.Key, baseLevel.Id.Value), out var found) && found is FamilyInstance column)
                    {
                        if (column.Location is LocationPoint location)
                        {
                            location.Point = new XYZ(Length.MmToFeet(spec.CentreMm.X), Length.MmToFeet(spec.CentreMm.Y), baseLevel.Elevation);
                        }

                        ColumnBuilder.SetType(column, symbol);
                        ColumnBuilder.SetLevels(column, top, 0.0, 0.0);
                        Parameters.Set(column, BuiltInParameter.ALL_MODEL_INSTANCE_COMMENTS, spec.Key);
                        updated++;
                        continue;
                    }

                    var placed = ColumnBuilder.Create(_document, spec.CentreMm, symbol, baseLevel, top, 0.0, 0.0);
                    Parameters.Set(placed, BuiltInParameter.ALL_MODEL_INSTANCE_COMMENTS, spec.Key);
                    existing[(spec.Key, baseLevel.Id.Value)] = placed;
                    created++;
                }
                catch (Exception ex) when (ex is RevitException or ArgumentException or InvalidOperationException)
                {
                    Note($"Column {spec.Name}: {ex.Message}");
                    skipped++;
                }
            }

            _columns = new InpCounts(created, updated, skipped);
        }

        private void Beams()
        {
            var existing = Keyed(FramingBuilder.Instances(_document), BeamLevel);
            var cache = new Dictionary<string, FamilySymbol>(StringComparer.Ordinal);
            int created = 0, updated = 0, skipped = 0;
            foreach (var spec in _request.Plan.Beams)
            {
                try
                {
                    if (LevelAt(spec.TopMm) is not { } level)
                    {
                        Note($"Beam {spec.Name}: no level at {spec.TopMm} mm, so it was skipped.");
                        skipped++;
                        continue;
                    }

                    var (symbol, note) = SectionTypes.Sized(_document, BuiltInCategory.OST_StructuralFraming, _beamBase, spec.TypeName, spec.WidthMm, spec.DepthMm, cache);
                    Note(note);
                    if (existing.TryGetValue((spec.Key, level.Id.Value), out var found) && found is FamilyInstance beam)
                    {
                        ColumnBuilder.SetType(beam, symbol);
                        Parameters.Set(beam, BuiltInParameter.ALL_MODEL_INSTANCE_COMMENTS, spec.Key);
                        updated++;
                        continue;
                    }

                    var placed = FramingBuilder.Create(_document, spec.StartMm, spec.EndMm, symbol, level, 0.0, stateJustification: true, disallowJoins: false);
                    Parameters.Set(placed, BuiltInParameter.ALL_MODEL_INSTANCE_COMMENTS, spec.Key);
                    Parameters.Set(placed, BuiltInParameter.ALL_MODEL_MARK, spec.Key);
                    existing[(spec.Key, level.Id.Value)] = placed;
                    created++;
                }
                catch (Exception ex) when (ex is RevitException or ArgumentException or InvalidOperationException)
                {
                    Note($"Beam {spec.Name}: {ex.Message}");
                    skipped++;
                }
            }

            _beams = new InpCounts(created, updated, skipped);
        }

        private void Slabs()
        {
            if (_request.Plan.Slabs.Count == 0)
            {
                return;
            }

            if (_floorBase is null)
            {
                Note("Slabs were skipped: there is no floor type in this model to make them from.");
                _slabs = new InpCounts(0, 0, _request.Plan.Slabs.Count);
                return;
            }

            var existing = Keyed(new FilteredElementCollector(_document).OfClass(typeof(Floor)).WhereElementIsNotElementType(), FloorLevel);
            var beams = Options.InsetSlabsToBeams ? InsetBeams() : [];
            var cache = new Dictionary<string, FloorType>(StringComparer.Ordinal);
            int created = 0, updated = 0, skipped = 0;
            foreach (var spec in _request.Plan.Slabs)
            {
                try
                {
                    if (LevelAt(spec.TopMm) is not { } level)
                    {
                        Note($"Slab {spec.Name}: no level at {spec.TopMm} mm, so it was skipped.");
                        skipped++;
                        continue;
                    }

                    if (existing.Remove((spec.Key, level.Id.Value), out var old))
                    {
                        _document.Delete(old.Id);
                        updated++;
                    }

                    var (floorType, note) = FloorBuilder.Sized(_document, _floorBase, spec.TypeName, spec.ThicknessMm, cache);
                    Note(note);
                    var corners = Options.InsetSlabsToBeams ? InpPlan.InsetToBeams(spec.CornersMm, spec.TopMm, beams) : spec.CornersMm;
                    if (corners is null)
                    {
                        Note($"Slab {spec.Name}: nothing is left of it once inset to the beams around it, so it was skipped.");
                        skipped++;
                        continue;
                    }

                    var (loop, _) = FootingBuilder.CurveLoopFrom(corners);
                    if (loop.NumberOfCurves() < 3)
                    {
                        Note($"Slab {spec.Name}: its outline has fewer than three usable edges, so it was skipped.");
                        skipped++;
                        continue;
                    }

                    var floor = Floor.Create(_document, [loop], floorType.Id, level.Id);
                    Parameters.Set(floor, BuiltInParameter.ALL_MODEL_INSTANCE_COMMENTS, spec.Key);
                    existing[(spec.Key, level.Id.Value)] = floor;
                    created++;
                }
                catch (Exception ex) when (ex is RevitException or ArgumentException or InvalidOperationException)
                {
                    Note($"Slab {spec.Name}: {ex.Message}");
                    skipped++;
                }
            }

            // As before: an update deletes and redraws the slab, so it counts as updated and as created.
            _slabs = new InpCounts(created, updated, skipped);
        }

        /// <summary>Every beam now in the model, as the slab inset sees it (plan ends, height, width; mm).</summary>
        private List<InsetBeam> InsetBeams()
        {
            var found = new List<InsetBeam>();
            foreach (var beam in FramingBuilder.Instances(_document))
            {
                if (beam.Location is not LocationCurve { Curve: { } curve })
                {
                    continue;
                }

                var a = curve.GetEndPoint(0);
                var b = curve.GetEndPoint(1);
                found.Add(new InsetBeam(
                    new Point2(Length.FeetToMm(a.X), Length.FeetToMm(a.Y)),
                    new Point2(Length.FeetToMm(b.X), Length.FeetToMm(b.Y)),
                    Length.FeetToMm((a.Z + b.Z) / 2.0),
                    FramingBuilder.WidthFeet(beam) is { } width ? Length.FeetToMm(width) : null));
            }

            return found;
        }

        /// <summary>Column over beam always; column and beam over slab unless the tool joined only columns and beams.</summary>
        private int Joins()
        {
            var columns = new FilteredElementCollector(_document).OfCategory(BuiltInCategory.OST_StructuralColumns).WhereElementIsNotElementType().ToElements().ToList();
            var beams = new FilteredElementCollector(_document).OfCategory(BuiltInCategory.OST_StructuralFraming).WhereElementIsNotElementType().ToElements().ToList();
            var tolerance = _request.Tool == InpTool.BimGeneration ? BimGenerationJoinTolerance : GeometryJoiner.ToleranceFeet;
            Add(GeometryJoiner.JoinOrdered(_document, columns, beams, tolerance));
            if (Options.JoinSlabs)
            {
                var floors = new FilteredElementCollector(_document).OfClass(typeof(Floor)).WhereElementIsNotElementType().ToElements().ToList();
                Add(GeometryJoiner.JoinOrdered(_document, columns, floors, tolerance));
                Add(GeometryJoiner.JoinOrdered(_document, beams, floors, tolerance));
            }

            return _joined;

            void Add((int Joined, int Failed) outcome)
            {
                _joined += outcome.Joined;
                _joinsFailed += outcome.Failed;
            }
        }

        /// <summary>(Comments key, level id) to element, for elements that carry a key.</summary>
        private static Dictionary<(string Key, long Level), Element> Keyed(IEnumerable<Element> elements, Func<Element, ElementId> level)
        {
            var found = new Dictionary<(string, long), Element>();
            foreach (var element in elements)
            {
                var key = element.get_Parameter(BuiltInParameter.ALL_MODEL_INSTANCE_COMMENTS)?.AsString();
                var levelId = level(element);
                if (!string.IsNullOrEmpty(key) && levelId != ElementId.InvalidElementId)
                {
                    found[(key, levelId.Value)] = element;
                }
            }

            return found;
        }

        private static ElementId BeamLevel(Element beam) =>
            beam.get_Parameter(BuiltInParameter.INSTANCE_REFERENCE_LEVEL_PARAM)?.AsElementId() is { } id && id != ElementId.InvalidElementId ? id : beam.LevelId;

        private static ElementId FloorLevel(Element floor) =>
            floor.get_Parameter(BuiltInParameter.LEVEL_PARAM)?.AsElementId() ?? ElementId.InvalidElementId;
    }
}
