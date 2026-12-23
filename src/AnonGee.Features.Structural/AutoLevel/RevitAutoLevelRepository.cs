using System.Globalization;
using AnonGee.Core.Diagnostics;
using AnonGee.Core.Levels;
using AnonGee.Core.Text;
using AnonGee.Core.Units;
using AnonGee.Revit.Documents;
using AnonGee.Revit.Elements;
using AnonGee.Revit.Threading;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;

namespace AnonGee.Features.Structural.AutoLevel;

/// <summary>Revit implementation of <see cref="IAutoLevelRepository"/>.</summary>
/// <remarks>
/// Ported from AutoLevel's <c>revit_ops.py</c>. Every call goes through the dispatcher, so it is
/// safe from the modeless window; only plain data comes back. Apply is one transaction,
/// "AnonGee · Auto Level", so one Ctrl+Z undoes the whole batch.
/// </remarks>
public sealed class RevitAutoLevelRepository : IAutoLevelRepository
{
    /// <summary>Name of the Apply transaction in Revit's Undo menu.</summary>
    public const string TransactionName = "AnonGee · Auto Level";

    // A level tagged in a section is normally annotated once; a document-wide sweep can hit
    // thousands of notes, so the scan stops here and says that it did.
    private const int MaxTextScan = 6000;

    // Area plans need an area scheme (ViewPlan.CreateAreaPlan), so they are not offered.
    private static readonly ViewFamily[] PlanFamilies = [ViewFamily.FloorPlan, ViewFamily.CeilingPlan, ViewFamily.StructuralPlan];

    private readonly IRevitDispatcher _revit;

    /// <summary>Creates the repository.</summary>
    public RevitAutoLevelRepository(IRevitDispatcher revit) =>
        _revit = revit ?? throw new ArgumentNullException(nameof(revit));

    /// <inheritdoc />
    public Task<LevelSnapshot> LoadAsync() =>
        _revit.RunAsync(app => Snapshot(app.RequireActiveDocument()));

    /// <inheritdoc />
    public Task<TextScan> ScanTextAsync(DocumentKey document, TextScope scope) =>
        _revit.RunAsync(app =>
        {
            var doc = app.RequireDocument(document);
            return CollectTexts(doc, app.ActiveUIDocument, scope);
        });

    /// <inheritdoc />
    public Task<LevelApplyReport> ApplyAsync(DocumentKey document, LevelChangeSet changes)
    {
        ArgumentNullException.ThrowIfNull(changes);
        return _revit.RunAsync(app =>
        {
            var doc = app.RequireDocument(document);
            var report = new ReportBuilder();
            doc.ChangeQuietly(TransactionName, () =>
            {
                // Deletes go first so their names are free for the renames and creates that
                // follow: the plan allows reusing the name of a level being removed.
                ApplyDeletes(doc, changes.Deletes, report);
                ApplyRenames(doc, changes.Renames, report);
                ApplyMoves(doc, changes.Moves, report);
                ApplyCreates(doc, changes.Creates, report);
                if (changes.CreateViews)
                {
                    ApplyViews(doc, changes.ViewTypeIds, changes.ViewTemplateId, report);
                }

                return true;
            }, out var revitWarnings);
            report.Warnings.AddRange(revitWarnings.Distinct());
            return report.Build();
        });
    }

    /// <inheritdoc />
    public Task<int> SelectAsync(DocumentKey document, IReadOnlyCollection<long> levelIds)
    {
        ArgumentNullException.ThrowIfNull(levelIds);
        return _revit.RunAsync(app =>
        {
            var doc = app.RequireDocument(document);
            var ids = levelIds.Select(id => new ElementId(id)).Where(id => doc.GetElement(id) is Level).ToList();
            app.ActiveUIDocument.Selection.SetElementIds(ids);
            return ids.Count;
        });
    }

    /// <inheritdoc />
    public Task<string?> OpenPlanAsync(DocumentKey document, long levelId) =>
        _revit.RunAsync(app =>
        {
            var doc = app.RequireDocument(document);
            var target = new ElementId(levelId);
            ViewPlan? best = null;
            foreach (var view in doc.AllOf<ViewPlan>())
            {
                if (view.IsTemplate || view.GenLevel is not { } level || !level.Id.Equals(target))
                {
                    continue;
                }

                // Any plan will do; a floor plan is what people mean by "the plan".
                if (best is null || view.ViewType == ViewType.FloorPlan)
                {
                    best = view;
                }
            }

            if (best is null)
            {
                return null;
            }

            app.ActiveUIDocument.RequestViewChange(best);
            return best.Name;
        });

    // ── reading the model ────────────────────────────────────────────

    private static LevelSnapshot Snapshot(Document doc)
    {
        var plans = PlansByLevel(doc);
        var units = doc.GetUnits();
        var levels = doc.InstancesOf<Level>()
            .Select(level =>
            {
                var id = level.Id.Value;
                return new ExistingLevel(
                    id,
                    level.Name,
                    Length.FeetToMm(level.Elevation),
                    FormatProjectLength(units, level.Elevation),
                    plans.TryGetValue(id, out var names) ? names : [],
                    HostedCount(doc, level.Id));
            })
            .OrderBy(l => l.ElevationMm)
            .ToList();

        var viewTypes = doc.AllOf<ViewFamilyType>()
            .Where(t => PlanFamilies.Contains(t.ViewFamily))
            .Select(t => new ViewTypeInfo(t.Id.Value, t.Name, t.ViewFamily.ToString()))
            .OrderBy(t => Array.IndexOf(PlanFamilies, Enum.Parse<ViewFamily>(t.Family)))
            .ThenBy(t => t.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();

        var templates = doc.AllOf<ViewPlan>()
            .Where(v => v.IsTemplate)
            .Select(v => new ViewTemplateInfo(v.Id.Value, v.Name))
            .OrderBy(t => t.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();

        return new LevelSnapshot(DocumentKey.Of(doc), doc.Title, levels, viewTypes, templates, CadLinks(doc));
    }

    /// <summary>The length as Revit's own properties palette shows it, so the numbers match.</summary>
    private static string FormatProjectLength(Units units, double feet)
    {
        try
        {
            return UnitFormatUtils.Format(units, SpecTypeId.Length, feet, false);
        }
        catch (Autodesk.Revit.Exceptions.ApplicationException ex)
        {
            FileLog.Info($"Auto Level: project units unreadable, showing mm: {ex.Message}");
            return Length.FeetToMm(feet).ToString("F0", CultureInfo.InvariantCulture) + " mm";
        }
    }

    /// <summary>{level id: plan view names} for every non-template plan view.</summary>
    private static Dictionary<long, List<string>> PlansByLevel(Document doc)
    {
        var plans = new Dictionary<long, List<string>>();
        foreach (var view in doc.AllOf<ViewPlan>())
        {
            if (view.IsTemplate || view.GenLevel is not { } level)
            {
                continue;
            }

            if (!plans.TryGetValue(level.Id.Value, out var names))
            {
                plans[level.Id.Value] = names = [];
            }

            names.Add(view.Name);
        }

        return plans;
    }

    /// <summary>How many model elements sit on this level, so a delete can say what it takes with it.</summary>
    private static int HostedCount(Document doc, ElementId levelId) =>
        new FilteredElementCollector(doc)
            .WhereElementIsNotElementType()
            .WherePasses(new ElementLevelFilter(levelId))
            .GetElementCount();

    /// <summary>Imported and linked CAD files; links carry the path that can be re-read.</summary>
    private static List<CadLinkInfo> CadLinks(Document doc)
    {
        var found = new List<CadLinkInfo>();
        foreach (var instance in doc.InstancesOf<ImportInstance>())
        {
            if (doc.GetElement(instance.GetTypeId()) is not { } cadType)
            {
                continue;
            }

            var path = string.Empty;
            if (cadType.IsExternalFileReference())
            {
                path = ModelPathUtils.ConvertModelPathToUserVisiblePath(cadType.GetExternalFileReference().GetAbsolutePath());
            }

            found.Add(new CadLinkInfo(cadType.Name, path));
        }

        return found
            .DistinctBy(c => (c.Name, c.Path))
            .OrderBy(c => c.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    /// <summary>Pulls annotation text, and exact spot elevations, out of the model.</summary>
    private static TextScan CollectTexts(Document doc, UIDocument? uiDoc, TextScope scope)
    {
        var view = uiDoc?.ActiveView;
        List<Element> elements;
        string origin;
        switch (scope)
        {
            case TextScope.Selection:
                var ids = uiDoc?.Selection.GetElementIds() ?? [];
                if (ids.Count == 0)
                {
                    throw new InvalidOperationException("Nothing selected — pick the level tags in Revit and scan again. The window stays open.");
                }

                elements = ids.Select(doc.GetElement).Where(e => e is not null).ToList();
                origin = string.Create(CultureInfo.InvariantCulture, $"Selection ({Plural.Of(ids.Count, "element")})");
                break;
            case TextScope.Document:
                elements = [.. doc.InstancesOf<TextNote>(), .. doc.InstancesOf<SpotDimension>()];
                origin = "Whole model";
                break;
            default:
                if (view is null)
                {
                    throw new InvalidOperationException("No active view to scan.");
                }

                elements =
                [
                    .. new FilteredElementCollector(doc, view.Id).OfClass(typeof(TextNote)).WhereElementIsNotElementType(),
                    .. new FilteredElementCollector(doc, view.Id).OfClass(typeof(SpotDimension)).WhereElementIsNotElementType(),
                ];
                origin = view.Name;
                break;
        }

        // Text positions are projected onto the view's up direction, so "higher on the sheet"
        // means a larger y whatever the view's orientation. The detector fits the scale itself.
        var originPoint = view?.Origin ?? XYZ.Zero;
        var up = view?.UpDirection ?? XYZ.BasisZ;

        var entries = new List<TextEntry>();
        var exact = new List<ExactElevation>();
        var truncated = false;
        foreach (var element in elements)
        {
            if (entries.Count + exact.Count >= MaxTextScan)
            {
                truncated = true;
                break;
            }

            if (element is TextNote note)
            {
                var text = note.Text ?? string.Empty;
                if (string.IsNullOrWhiteSpace(text))
                {
                    continue;
                }

                var coord = note.Coord;
                entries.Add(new TextEntry(text, "Text note", Length.FeetToMm(coord.X), Length.FeetToMm((coord - originPoint).DotProduct(up))));
            }
            else if (element is SpotDimension spot && spot.Origin is { } point)
            {
                exact.Add(new ExactElevation(Length.FeetToMm(point.Z), "Spot elevation"));
            }
        }

        var parts = new List<string>();
        if (entries.Count > 0)
        {
            parts.Add(string.Create(CultureInfo.InvariantCulture, $"{Plural.Of(entries.Count, "text note")}"));
        }

        if (exact.Count > 0)
        {
            parts.Add(string.Create(CultureInfo.InvariantCulture, $"{Plural.Of(exact.Count, "spot elevation")}"));
        }

        if (truncated)
        {
            parts.Add(string.Create(CultureInfo.InvariantCulture, $"stopped at {MaxTextScan}"));
        }

        return new TextScan(entries, exact, origin, parts.Count > 0 ? string.Join(", ", parts) : "nothing to read here");
    }

    // ── writing ──────────────────────────────────────────────────────

    private static void ApplyDeletes(Document doc, IReadOnlyList<LevelDelete> deletes, ReportBuilder report)
    {
        foreach (var item in deletes)
        {
            var id = new ElementId(item.Id);
            if (doc.GetElement(id) is null)
            {
                continue;
            }

            try
            {
                var removed = doc.Delete(id);
                report.Deleted++;
                var extra = (removed?.Count ?? 1) - 1;
                if (extra > 0)
                {
                    report.Warnings.Add(string.Create(CultureInfo.InvariantCulture, $"\"{item.Name}\" took {Plural.Of(extra, "dependent element")} with it."));
                }
            }
            catch (Autodesk.Revit.Exceptions.ApplicationException ex)
            {
                report.Errors.Add($"Couldn't delete \"{item.Name}\": {ex.Message}");
            }
        }
    }

    /// <summary>
    /// Renames in two passes. Swapping names in one go ("Level 2" to "Level 3" while "Level 3"
    /// goes to "Level 4") collides the moment the first one lands, so every renamed level is
    /// parked on a unique placeholder first and given its real name second.
    /// </summary>
    private static void ApplyRenames(Document doc, IReadOnlyList<LevelRename> renames, ReportBuilder report)
    {
        var parked = new List<(Level Level, LevelRename Item)>();
        for (var index = 0; index < renames.Count; index++)
        {
            var item = renames[index];
            if (doc.GetElement(new ElementId(item.Id)) is not Level level)
            {
                report.Errors.Add($"Level \"{item.Was}\" is no longer in the model.");
                continue;
            }

            try
            {
                level.Name = ParkingName(index, item.Id);
                parked.Add((level, item));
            }
            catch (Autodesk.Revit.Exceptions.ApplicationException ex)
            {
                report.Errors.Add($"{item.Was}: {ex.Message}");
            }
        }

        foreach (var (level, item) in parked)
        {
            try
            {
                level.Name = item.Name;
                report.Renamed++;
            }
            catch (Autodesk.Revit.Exceptions.ApplicationException ex)
            {
                report.Errors.Add($"{item.Name}: {ex.Message}");
                RestoreName(level, item.Was);
            }
        }
    }

    /// <summary>Puts the original name back rather than leave a placeholder.</summary>
    private static void RestoreName(Level level, string name)
    {
        try
        {
            level.Name = name;
        }
        catch (Autodesk.Revit.Exceptions.ApplicationException ex)
        {
            FileLog.Error($"Auto Level: could not restore the name \"{name}\"", ex);
        }
    }

    /// <summary>
    /// A parking name Revit accepts. The first pyRevit version bracketed it with tildes, which
    /// Revit forbids, so every rename failed on the parking step and reported the level's old
    /// name. Underscores are legal.
    /// </summary>
    internal static string ParkingName(int index, long id) =>
        string.Create(CultureInfo.InvariantCulture, $"__AutoLevel_parking_{index}_{id}__");

    private static void ApplyMoves(Document doc, IReadOnlyList<LevelMove> moves, ReportBuilder report)
    {
        foreach (var item in moves)
        {
            if (doc.GetElement(new ElementId(item.Id)) is not Level level)
            {
                report.Errors.Add($"Level \"{item.Name}\" is no longer in the model.");
                continue;
            }

            try
            {
                level.Elevation = Length.MmToFeet(item.ElevationMm);
                report.Moved++;
            }
            catch (Autodesk.Revit.Exceptions.ApplicationException ex)
            {
                report.Errors.Add($"{item.Name}: {ex.Message}");
            }
        }
    }

    private static void ApplyCreates(Document doc, IReadOnlyList<LevelCreate> creates, ReportBuilder report)
    {
        var taken = doc.InstancesOf<Level>().Select(l => l.Name).ToList();
        foreach (var item in creates)
        {
            Level level;
            try
            {
                level = Level.Create(doc, Length.MmToFeet(item.ElevationMm));
            }
            catch (Autodesk.Revit.Exceptions.ApplicationException ex)
            {
                report.Errors.Add($"Couldn't create \"{item.Name}\": {ex.Message}");
                continue;
            }

            report.Created++;
            report.NewLevelIds.Add(level.Id);
            var wanted = item.Name.Trim();
            if (wanted.Length == 0)
            {
                taken.Add(level.Name);
                continue;
            }

            var name = LevelNaming.UniqueName(wanted, taken);
            try
            {
                level.Name = name;
                taken.Add(name);
            }
            catch (Autodesk.Revit.Exceptions.ApplicationException ex)
            {
                taken.Add(level.Name);
                report.Warnings.Add($"Kept Revit's name for \"{wanted}\": {ex.Message}");
            }
        }
    }

    private static void ApplyViews(Document doc, IReadOnlyList<long> viewTypeIds, long? templateId, ReportBuilder report)
    {
        foreach (var levelId in report.NewLevelIds)
        {
            foreach (var typeId in viewTypeIds)
            {
                ViewPlan view;
                try
                {
                    view = ViewPlan.Create(doc, new ElementId(typeId), levelId);
                    report.Views++;
                }
                catch (Autodesk.Revit.Exceptions.ApplicationException ex)
                {
                    report.Warnings.Add($"View not created: {ex.Message}");
                    continue;
                }

                if (templateId is { } template)
                {
                    try
                    {
                        view.ViewTemplateId = new ElementId(template);
                    }
                    catch (Autodesk.Revit.Exceptions.ApplicationException ex)
                    {
                        report.Warnings.Add($"Couldn't apply the view template to \"{view.Name}\": {ex.Message}");
                    }
                }
            }
        }
    }

    /// <summary>Collects what Apply did while it runs.</summary>
    private sealed class ReportBuilder
    {
        public int Created { get; set; }

        public int Renamed { get; set; }

        public int Moved { get; set; }

        public int Deleted { get; set; }

        public int Views { get; set; }

        public List<string> Errors { get; } = [];

        public List<string> Warnings { get; } = [];

        public List<ElementId> NewLevelIds { get; } = [];

        public LevelApplyReport Build() => new(Created, Renamed, Moved, Deleted, Views, Errors, Warnings);
    }
}
