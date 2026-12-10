using System.Globalization;
using AnonGee.Core.Diagnostics;
using AnonGee.Core.Geometry2D;
using AnonGee.Core.Sheets;
using AnonGee.Core.Text;
using AnonGee.Revit.Documents;
using AnonGee.Revit.Elements;
using AnonGee.Revit.Sheets;
using AnonGee.Revit.Threading;
using Autodesk.Revit.DB;

namespace AnonGee.Features.Documentation.SheetManager;

/// <summary>Revit implementation of <see cref="ISheetManagerRepository"/>.</summary>
/// <remarks>
/// Applying a sheet list is one transaction ("AnonGee · Sheet Manager") with a sub-transaction
/// per row: a row Revit refuses is rolled back alone and reported, the others stay, and one
/// Ctrl+Z undoes the whole run.
/// </remarks>
public sealed class RevitSheetManagerRepository : ISheetManagerRepository
{
    /// <summary>Space kept free inside the title block when placing views: 15 mm, in feet.</summary>
    public const double PlacementMargin = 15 / 304.8;

    /// <summary>Space between placed views: 10 mm, in feet.</summary>
    public const double PlacementGap = 10 / 304.8;

    private readonly IRevitDispatcher _revit;

    /// <summary>Creates the repository.</summary>
    public RevitSheetManagerRepository(IRevitDispatcher revit) =>
        _revit = revit ?? throw new ArgumentNullException(nameof(revit));

    /// <inheritdoc />
    public Task<SheetManagerSnapshot> LoadAsync() =>
        _revit.RunAsync(app =>
        {
            var document = app.RequireActiveDocument();
            return new SheetManagerSnapshot(DocumentKey.Of(document), ReadCatalog(document), ReadViewports(document));
        });

    /// <inheritdoc />
    public Task<SheetApplyResult> ApplyAsync(DocumentKey document, IReadOnlyList<SheetPlanItem> items)
    {
        ArgumentNullException.ThrowIfNull(items);
        var rows = items.Where(i => i.WillApply).ToList();
        return _revit.RunAsync(app =>
        {
            var doc = app.RequireDocument(document);
            return doc.Change("AnonGee · Sheet Manager", () => Apply(doc, rows));
        });
    }

    /// <inheritdoc />
    public Task<AlignResult> AlignAsync(DocumentKey document, long referenceViewportId, IReadOnlyList<long> targetViewportIds, ViewportAnchor anchor)
    {
        ArgumentNullException.ThrowIfNull(targetViewportIds);
        return _revit.RunAsync(app =>
        {
            var doc = app.RequireDocument(document);

            // Read positions now, not from the snapshot: viewports may have moved since it was taken.
            var reference = doc.GetElement(new ElementId(referenceViewportId)) as Viewport
                ?? throw new InvalidOperationException("The reference viewport is no longer in the model. Reload and pick it again.");
            var targets = targetViewportIds
                .Select(id => doc.GetElement(new ElementId(id)) as Viewport)
                .OfType<Viewport>()
                .ToDictionary(v => v.Id.Value);
            var gone = targetViewportIds.Count - targets.Count;

            var moves = ViewportAlignment.Plan(Info(reference), targets.Values.Select(Info), anchor, out var skipped);
            if (moves.Count > 0)
            {
                doc.Change("AnonGee · Align Viewports", () =>
                {
                    foreach (var move in moves)
                    {
                        targets[move.Target.Id].MoveOnSheet(move.Offset);
                    }
                });
            }

            return new AlignResult(moves.Count, targets.Count - moves.Count - skipped.Count, skipped.Count + gone);
        });
    }

    private static SheetApplyResult Apply(Document doc, IReadOnlyList<SheetPlanItem> rows)
    {
        int created = 0, updated = 0, placed = 0;
        var failures = new List<string>();
        var crowded = new List<string>();
        foreach (var row in rows)
        {
            using var sub = new SubTransaction(doc);
            sub.Start();
            try
            {
                var sheet = row.Action == SheetAction.Create ? Create(doc, row) : Existing(doc, row);
                if (row.NewName is not null)
                {
                    sheet.Name = row.NewName;
                }

                if (row.Action == SheetAction.Update && row.TitleBlockId is long titleBlock)
                {
                    sheet.SetTitleBlockType(new ElementId(titleBlock));
                }

                foreach (var change in row.Parameters)
                {
                    if (!SetValue(sheet, change.Name, change.NewValue))
                    {
                        failures.Add($"{row.Number}: {change.Name} could not be set to \"{change.NewValue}\" (read-only or wrong type)");
                    }
                }

                placed += PlaceViews(doc, sheet, row, failures, crowded);
                sub.Commit();
                if (row.Action == SheetAction.Create)
                {
                    created++;
                }
                else
                {
                    updated++;
                }
            }
            catch (Autodesk.Revit.Exceptions.ApplicationException ex)
            {
                sub.RollBack();
                FileLog.Info($"Sheet Manager: {row.Number} skipped: {ex.Message}");
                failures.Add($"{row.Number}: {ex.Message}");
            }
            catch (InvalidOperationException ex)
            {
                sub.RollBack();
                failures.Add($"{row.Number}: {ex.Message}");
            }
        }

        return new SheetApplyResult(created, updated, placed, failures, crowded);
    }

    private static ViewSheet Create(Document doc, SheetPlanItem row)
    {
        var sheet = ViewSheet.Create(doc, row.TitleBlockId is long id ? new ElementId(id) : ElementId.InvalidElementId);
        sheet.SheetNumber = row.Number;
        return sheet;
    }

    private static ViewSheet Existing(Document doc, SheetPlanItem row) =>
        doc.GetElement(new ElementId(row.ExistingId ?? -1)) as ViewSheet
            ?? throw new InvalidOperationException("the sheet is no longer in the model");

    /// <summary>Sets a value on the sheet, else on its title block (where most title-block fields live).</summary>
    private static bool SetValue(ViewSheet sheet, string name, string value)
    {
        var parameter = sheet.LookupParameter(name);
        if (parameter is { IsReadOnly: false })
        {
            return parameter.TrySetFromText(value);
        }

        return sheet.TitleBlocks()
            .Select(t => t.LookupParameter(name))
            .FirstOrDefault(p => p is { IsReadOnly: false })
            .TrySetFromText(value);
    }

    /// <summary>Places the row's views at the drawing-area centre, then lays the new ones out in rows.</summary>
    private static int PlaceViews(Document doc, ViewSheet sheet, SheetPlanItem row, List<string> failures, List<string> crowded)
    {
        if (row.ViewsToPlace.Count == 0)
        {
            return 0;
        }

        doc.Regenerate(); // A new or changed title block has no extents until regenerated.
        var area = sheet.DrawingArea().Inset(PlacementMargin);
        var centre = new XYZ(area.Centre.X, area.Centre.Y, 0);
        var placed = new List<Element>();
        foreach (var wanted in row.ViewsToPlace)
        {
            if (doc.GetElement(new ElementId(wanted.Id)) is not View view)
            {
                failures.Add($"{row.Number}: {wanted.Name} is no longer in the model");
                continue;
            }

            try
            {
                placed.Add(sheet.Place(view, centre));
            }
            catch (Exception ex) when (ex is InvalidOperationException or Autodesk.Revit.Exceptions.ApplicationException)
            {
                failures.Add($"{row.Number}: {ex.Message}");
            }
        }

        if (placed.Count == 0)
        {
            return 0;
        }

        doc.Regenerate(); // Viewport boxes are known only after regeneration.
        var boxes = placed.Select(p => p.BoxOn(sheet)).ToList();
        var layout = ViewportLayout.Arrange(area, boxes.Select(b => (b.Width, b.Height)).ToList(), PlacementGap);
        for (var i = 0; i < placed.Count; i++)
        {
            placed[i].MoveOnSheet(layout.Centres[i] - boxes[i].Centre);
        }

        if (!layout.Fits)
        {
            crowded.Add(row.Number);
        }

        return placed.Count;
    }

    private static SheetCatalog ReadCatalog(Document doc)
    {
        var titleBlocks = doc.TitleBlockTypes()
            .Select(t => new TitleBlockType(t.Id.Value, t.FamilyName, t.Name))
            .OrderBy(t => t.DisplayName, NaturalComparer.Instance)
            .ToList();

        var sheets = doc.AllOf<ViewSheet>();
        var onSheet = doc.InstancesOf<Viewport>()
            .GroupBy(v => v.ViewId.Value)
            .ToDictionary(g => g.Key, g => (doc.GetElement(g.First().SheetId) as ViewSheet)?.SheetNumber);

        var views = new List<PlaceableView>();
        foreach (var view in doc.AllOf<View>())
        {
            if (Kind(view) is PlaceableKind kind)
            {
                views.Add(new PlaceableView(view.Id.Value, view.Name, view.TypeLabel(), kind,
                    kind == PlaceableKind.View ? onSheet.GetValueOrDefault(view.Id.Value) : null));
            }
        }

        var parameterNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var existing = sheets.Select(s => ReadSheet(s, parameterNames)).ToList();
        return new SheetCatalog(existing, titleBlocks, views, parameterNames);
    }

    /// <summary>How a view goes on a sheet, or null when it cannot (templates, sheets, browsers, revision schedules).</summary>
    private static PlaceableKind? Kind(View view)
    {
        if (view.IsTemplate || view is ViewSheet)
        {
            return null;
        }

        if (view is ViewSchedule schedule)
        {
            return schedule.IsTitleblockRevisionSchedule || schedule.IsInternalKeynoteSchedule ? null : PlaceableKind.Schedule;
        }

        return view.ViewType switch
        {
            ViewType.Legend => PlaceableKind.Legend,
            ViewType.FloorPlan or ViewType.CeilingPlan or ViewType.EngineeringPlan or ViewType.AreaPlan or ViewType.Elevation
                or ViewType.Section or ViewType.Detail or ViewType.ThreeD or ViewType.DraftingView or ViewType.Rendering => PlaceableKind.View,
            _ => null,
        };
    }

    private static ExistingSheet ReadSheet(ViewSheet sheet, HashSet<string> parameterNames)
    {
        var titleBlocks = sheet.TitleBlocks();
        var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var owners = new List<Element> { sheet };
        owners.AddRange(titleBlocks);
        foreach (var owner in owners)
        {
            foreach (Parameter parameter in owner.Parameters)
            {
                var name = parameter.Definition?.Name;
                if (string.IsNullOrEmpty(name) || values.ContainsKey(name))
                {
                    continue; // The sheet's own parameter wins over the title block's of the same name.
                }

                values[name] = parameter.DisplayValue();
                if (!parameter.IsReadOnly && parameter.StorageType is StorageType.String or StorageType.Integer or StorageType.Double
                    && !SheetListFormat.IsFixedColumn(name))
                {
                    parameterNames.Add(name);
                }
            }
        }

        // Viewports in creation order, then schedules (revision schedules inside the title block left out).
        var viewIds = new FilteredElementCollector(sheet.Document, sheet.Id).OfClass(typeof(Viewport)).Cast<Viewport>()
            .Select(v => v.ViewId.Value)
            .Concat(new FilteredElementCollector(sheet.Document, sheet.Id).OfClass(typeof(ScheduleSheetInstance)).Cast<ScheduleSheetInstance>()
                .Where(s => !s.IsTitleblockRevisionSchedule)
                .Select(s => s.ScheduleId.Value))
            .Distinct()
            .ToList();

        return new ExistingSheet(sheet.Id.Value, sheet.SheetNumber, sheet.Name,
            titleBlocks.Count > 0 ? titleBlocks[0].GetTypeId().Value : null, viewIds, values);
    }

    private static List<SheetViewports> ReadViewports(Document doc)
    {
        var bySheet = doc.InstancesOf<Viewport>().ToLookup(v => v.SheetId.Value);
        return doc.AllOf<ViewSheet>()
            .Where(s => !s.IsPlaceholder)
            .OrderBy(s => s.SheetNumber, NaturalComparer.Instance)
            .Select(s => new SheetViewports(s.Id.Value, s.SheetNumber, s.Name,
                bySheet[s.Id.Value].Select(Info).OrderBy(v => v.ViewName, NaturalComparer.Instance).ToList()))
            .ToList();
    }

    private static ViewportInfo Info(Viewport viewport)
    {
        var view = viewport.Document.GetElement(viewport.ViewId) as View;
        return new ViewportInfo(
            viewport.Id.Value,
            viewport.SheetId.Value,
            view?.Name ?? viewport.Id.Value.ToString(CultureInfo.InvariantCulture),
            view?.ViewType.ToString() ?? string.Empty,
            view?.Scale ?? 1,
            viewport.BoxOn((ViewSheet)viewport.Document.GetElement(viewport.SheetId)),
            viewport.ModelOriginOnSheet());
    }
}
