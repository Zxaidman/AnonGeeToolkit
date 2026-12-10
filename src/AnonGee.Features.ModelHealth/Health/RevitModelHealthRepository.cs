using System.IO;
using AnonGee.Core.Diagnostics;
using AnonGee.Core.ModelHealth;
using AnonGee.Revit.Documents;
using AnonGee.Revit.Elements;
using AnonGee.Revit.Selection;
using AnonGee.Revit.Threading;
using Autodesk.Revit.DB;

namespace AnonGee.Features.ModelHealth.Health;

/// <summary>Revit implementation of <see cref="IModelHealthRepository"/>. Read-only: it never opens a transaction.</summary>
/// <remarks>
/// Each figure is read on its own and a failure in one (an API refusal on an odd model)
/// becomes a "not measured" check instead of failing the whole scan. The shared scanners
/// (<see cref="FamilyUsage"/>, <see cref="CadInstances"/>) each make one collector pass.
/// </remarks>
public sealed class RevitModelHealthRepository : IModelHealthRepository
{
    private const double BytesPerMegabyte = 1024d * 1024d;
    private const string ImportedPatternPrefix = "IMPORT-";

    private readonly IRevitDispatcher _revit;

    /// <summary>Creates the repository.</summary>
    public RevitModelHealthRepository(IRevitDispatcher revit) =>
        _revit = revit ?? throw new ArgumentNullException(nameof(revit));

    /// <inheritdoc />
    public Task<HealthSnapshot> ScanAsync(CancellationToken cancellationToken = default) =>
        _revit.RunAsync(app =>
        {
            var document = app.RequireActiveDocument();
            var scan = new HealthScan(
                ModelName: document.Title,
                ModelPath: PathOf(document),
                ReadAt: DateTime.Now,
                Warnings: Warnings(document),
                Families: FamilyUsage.Scan(document),
                Cad: CadInstances.Scan(document),
                Measures:
                [
                    Measure(HealthKeys.FileSize, () => FileSize(document)),
                    Measure(HealthKeys.Purgeable, () => Purgeable(document)),
                    Measure(HealthKeys.ViewsNotOnSheets, () => HealthMeasure.Count(HealthKeys.ViewsNotOnSheets, ViewsNotOnSheets(document))),
                    Measure(HealthKeys.Groups, () => Groups(document)),
                    Measure(HealthKeys.Images, () => Images(document)),
                    Measure(HealthKeys.ImportedLinePatterns, () => HealthMeasure.Count(HealthKeys.ImportedLinePatterns, ImportedLinePatterns(document))),
                    Measure(HealthKeys.DesignOptions, () => HealthMeasure.Count(HealthKeys.DesignOptions, Count<DesignOption>(document))),
                    Measure(HealthKeys.Elements, () => HealthMeasure.Count(HealthKeys.Elements, ModelElements(document))),
                ]);
            return new HealthSnapshot(DocumentKey.Of(document), scan);
        }, cancellationToken);

    /// <inheritdoc />
    public Task<int> SelectAsync(DocumentKey document, IReadOnlyCollection<long> ids)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(ids);
        return _revit.RunAsync(app =>
        {
            app.RequireDocument(document);
            return app.ActiveUIDocument.SelectAndShow(ids);
        });
    }

    /// <summary>Runs one figure; a Revit refusal becomes "not measured" with the reason, logged.</summary>
    private static HealthMeasure Measure(string key, Func<HealthMeasure> read)
    {
        try
        {
            return read();
        }
        catch (Autodesk.Revit.Exceptions.ApplicationException ex)
        {
            FileLog.Error($"Model Health: could not read {key}", ex);
            return HealthMeasure.Missing(key, "Revit could not report this");
        }
        catch (InvalidOperationException ex)
        {
            FileLog.Error($"Model Health: could not read {key}", ex);
            return HealthMeasure.Missing(key, "Revit could not report this");
        }
    }

    private static string PathOf(Document document)
    {
        if (document.IsWorkshared && !document.IsDetached)
        {
            try
            {
                var central = document.GetWorksharingCentralModelPath();
                if (central is not null)
                {
                    return ModelPathUtils.ConvertModelPathToUserVisiblePath(central);
                }
            }
            catch (Autodesk.Revit.Exceptions.ApplicationException)
            {
                // Fall back to the local path below.
            }
        }

        return document.PathName ?? string.Empty;
    }

    private static List<WarningRecord> Warnings(Document document) =>
        document.GetWarnings()
            .Select(w => new WarningRecord(
                w.GetFailureDefinitionId()?.Guid.ToString() ?? string.Empty,
                w.GetDescriptionText() ?? string.Empty,
                w.GetSeverity().ToString(),
                w.GetFailingElements().Select(id => id.Value).ToList(),
                w.GetAdditionalElements().Select(id => id.Value).ToList()))
            .ToList();

    /// <summary>
    /// Size of the saved file. Revit has no per-element size, so this is the one size figure
    /// there is; it reflects the last save. Cloud and never-saved models have no local file.
    /// </summary>
    private static HealthMeasure FileSize(Document document)
    {
        var path = document.PathName;
        if (string.IsNullOrEmpty(path))
        {
            return HealthMeasure.Missing(HealthKeys.FileSize, "Not saved yet");
        }

        if (document.IsModelInCloud)
        {
            return HealthMeasure.Missing(HealthKeys.FileSize, "Cloud model: no local file to measure");
        }

        try
        {
            var file = new FileInfo(path);
            return file.Exists
                ? HealthMeasure.Count(HealthKeys.FileSize, Math.Round(file.Length / BytesPerMegabyte, 1))
                : HealthMeasure.Missing(HealthKeys.FileSize, "File not found on disk");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            return HealthMeasure.Missing(HealthKeys.FileSize, "File not readable");
        }
    }

    /// <summary>What Purge Unused would remove now (one pass; Purge itself repeats it for nested items).</summary>
    private static HealthMeasure Purgeable(Document document) =>
        HealthMeasure.Count(HealthKeys.Purgeable, document.GetUnusedElements(new HashSet<ElementId>()).Count);

    /// <summary>Graphical views (plans, sections, 3D, drafting, legends...) on no sheet. Schedules and templates are not counted.</summary>
    private static int ViewsNotOnSheets(Document document)
    {
        var placed = new HashSet<ElementId>(
            new FilteredElementCollector(document).OfClass(typeof(Viewport)).Cast<Viewport>().Select(v => v.ViewId));
        return new FilteredElementCollector(document).OfClass(typeof(View)).Cast<View>()
            .Count(v => !v.IsTemplate && IsGraphical(v.ViewType) && !placed.Contains(v.Id));
    }

    private static bool IsGraphical(ViewType type) => type is ViewType.FloorPlan or ViewType.CeilingPlan or ViewType.Elevation
        or ViewType.ThreeD or ViewType.DraftingView or ViewType.Legend or ViewType.EngineeringPlan or ViewType.AreaPlan
        or ViewType.Section or ViewType.Detail or ViewType.Walkthrough or ViewType.Rendering;

    private static HealthMeasure Groups(Document document)
    {
        var ids = new FilteredElementCollector(document).OfClass(typeof(Group)).WhereElementIsNotElementType()
            .Select(g => g.Id.Value).Order().ToList();
        return new HealthMeasure(HealthKeys.Groups, ids.Count, ids);
    }

    /// <summary>Image types (each holds a copy of the picture); the placed images are offered for selection.</summary>
    private static HealthMeasure Images(Document document)
    {
        var placed = new FilteredElementCollector(document).OfClass(typeof(ImageInstance))
            .Select(i => i.Id.Value).Order().ToList();
        return new HealthMeasure(HealthKeys.Images, Count<ImageType>(document), placed);
    }

    private static int ImportedLinePatterns(Document document) =>
        new FilteredElementCollector(document).OfClass(typeof(LinePatternElement))
            .Count(p => p.Name.StartsWith(ImportedPatternPrefix, StringComparison.OrdinalIgnoreCase));

    /// <summary>Placed elements with a model category, the usual sense of "how big is this model".</summary>
    private static int ModelElements(Document document) =>
        new FilteredElementCollector(document).WhereElementIsNotElementType().WhereElementIsViewIndependent()
            .Count(e => e.Category is { CategoryType: CategoryType.Model });

    private static int Count<T>(Document document)
        where T : Element =>
        new FilteredElementCollector(document).OfClass(typeof(T)).GetElementCount();
}
