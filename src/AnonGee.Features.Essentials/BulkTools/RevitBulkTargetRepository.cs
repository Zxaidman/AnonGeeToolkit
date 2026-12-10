using System.Globalization;
using System.Text;
using AnonGee.Core.Diagnostics;
using AnonGee.Core.Results;
using AnonGee.Core.Text;
using AnonGee.Revit.Documents;
using AnonGee.Revit.Threading;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Architecture;

namespace AnonGee.Features.Essentials.BulkTools;

/// <summary>Revit implementation of <see cref="IBulkTargetRepository"/>.</summary>
/// <remarks>
/// Ported from <c>lib/anongee_bulktools</c> and extended to every kind in <see cref="BulkTarget"/>.
/// Every call goes through the dispatcher, so it is safe from a modeless window. Each change
/// is one transaction, named "AnonGee · Delete Views" and so on in Revit's Undo menu, so one
/// Ctrl+Z brings the whole batch back.
/// </remarks>
public sealed class RevitBulkTargetRepository : IBulkTargetRepository
{
    private readonly IRevitDispatcher _revit;

    /// <summary>Creates the repository.</summary>
    public RevitBulkTargetRepository(IRevitDispatcher revit) =>
        _revit = revit ?? throw new ArgumentNullException(nameof(revit));

    /// <inheritdoc />
    public Task<BulkSnapshot> LoadAsync(BulkTarget target) =>
        _revit.RunAsync(app =>
        {
            var document = app.RequireActiveDocument();
            var items = Collect(document, target)
                .Where(i => !string.IsNullOrEmpty(i.Name))
                .OrderBy(i => i.Name, NaturalComparer.Instance)
                .ToList();
            return new BulkSnapshot(DocumentKey.Of(document), items);
        });

    /// <inheritdoc />
    public Task<IReadOnlyDictionary<long, ItemImpact>> InspectAsync(BulkTarget target, DocumentKey document, IReadOnlyCollection<long> ids)
    {
        ArgumentNullException.ThrowIfNull(ids);
        return _revit.RunAsync<IReadOnlyDictionary<long, ItemImpact>>(app =>
        {
            var doc = app.RequireDocument(document);
            var usedBy = UsageIndex(doc, target);
            var result = new Dictionary<long, ItemImpact>();
            foreach (var id in ids)
            {
                result[id] = Inspect(doc, id, usedBy);
            }

            return result;
        });
    }

    /// <inheritdoc />
    public Task<OperationSummary> DeleteAsync(BulkTarget target, DocumentKey document, IReadOnlyCollection<long> ids)
    {
        ArgumentNullException.ThrowIfNull(ids);
        var info = BulkTargetInfo.For(target);
        if (!info.CanDelete)
        {
            throw new NotSupportedException($"Bulk Delete does not delete {info.Plural}.");
        }

        return _revit.RunAsync(app =>
        {
            var doc = app.RequireDocument(document);
            return doc.Change($"AnonGee · Delete {info.Title}", () =>
            {
                int done = 0, skipped = 0;
                foreach (var id in ids)
                {
                    try
                    {
                        // An earlier delete may already have taken this one with it.
                        if (doc.GetElement(new ElementId(id)) is null)
                        {
                            skipped++;
                            continue;
                        }

                        var deleted = doc.Delete(new ElementId(id));
                        if (deleted is { Count: > 0 })
                        {
                            done++;
                        }
                        else
                        {
                            skipped++;
                        }
                    }
                    catch (Autodesk.Revit.Exceptions.ApplicationException ex)
                    {
                        // Built-in, the active view, the last of its kind: Revit refuses, the rest go ahead.
                        FileLog.Info($"Delete {info.Noun} {id} skipped: {ex.Message}");
                        skipped++;
                    }
                }

                return new OperationSummary(done, skipped);
            });
        });
    }

    /// <inheritdoc />
    public Task<OperationSummary> RenameAsync(BulkTarget target, DocumentKey document, IReadOnlyCollection<RenameStep> steps)
    {
        ArgumentNullException.ThrowIfNull(steps);
        var info = BulkTargetInfo.For(target);
        return _revit.RunAsync(app =>
        {
            var doc = app.RequireDocument(document);
            return doc.Change($"AnonGee · Rename {info.Title}", () =>
            {
                int done = 0, skipped = 0;
                foreach (var step in steps)
                {
                    try
                    {
                        if (Rename(doc, target, step))
                        {
                            done++;
                        }
                        else
                        {
                            skipped++;
                        }
                    }
                    catch (Exception ex) when (ex is Autodesk.Revit.Exceptions.ApplicationException or InvalidOperationException)
                    {
                        // Duplicate name, a system element, a shared parameter: Revit will not rename it.
                        FileLog.Info($"Rename {info.Noun} '{step.OldName}' skipped: {ex.Message}");
                        skipped++;
                    }
                }

                return new OperationSummary(done, skipped);
            });
        });
    }

    // ── Reading ──────────────────────────────────────────────────────────────

    private static IEnumerable<NamedItem> Collect(Document document, BulkTarget target) => target switch
    {
        BulkTarget.Views => Views(document, templates: false),
        BulkTarget.ViewTemplates => Views(document, templates: true),
        BulkTarget.Sheets => Of<ViewSheet>(document).Select(s => new NamedItem(s.Id.Value, s.Name, s.SheetNumber)),
        BulkTarget.Families => Of<Family>(document).Select(f => new NamedItem(f.Id.Value, f.Name, f.FamilyCategory?.Name ?? string.Empty)),
        BulkTarget.FamilyTypes => FamilyTypes(document),
        BulkTarget.Levels => Of<Level>(document).Select(l => new NamedItem(l.Id.Value, l.Name)),
        BulkTarget.Grids => Of<Grid>(document).Select(g => new NamedItem(g.Id.Value, g.Name)),
        BulkTarget.Rooms => Rooms(document),
        BulkTarget.Materials => Of<Material>(document).Select(m => new NamedItem(m.Id.Value, m.Name, m.MaterialClass ?? string.Empty)),
        BulkTarget.Filters => Of<ParameterFilterElement>(document).Select(f => new NamedItem(f.Id.Value, f.Name, "Rules"))
            .Concat(Of<SelectionFilterElement>(document).Select(f => new NamedItem(f.Id.Value, f.Name, "Selection"))),
        BulkTarget.LinePatterns => Of<LinePatternElement>(document).Select(p => new NamedItem(p.Id.Value, p.Name)),
        BulkTarget.FillPatterns => Of<FillPatternElement>(document).Select(p => new NamedItem(p.Id.Value, p.Name)),
        BulkTarget.LineStyles => LineStyles(document),
        BulkTarget.Worksets => Worksets(document),
        BulkTarget.Parameters => Of<ParameterElement>(document).Select(p => new NamedItem(p.Id.Value, p.Name, ParameterKind(p))),
        _ => throw new ArgumentOutOfRangeException(nameof(target), target, null),
    };

    private static IEnumerable<T> Of<T>(Document document)
        where T : Element =>
        new FilteredElementCollector(document).OfClass(typeof(T)).Cast<T>();

    private static IEnumerable<NamedItem> Views(Document document, bool templates) =>
        Of<View>(document)
            .Where(v => v.IsTemplate == templates && v is not ViewSheet
                && v.ViewType is not (ViewType.ProjectBrowser or ViewType.SystemBrowser or ViewType.Internal
                    or ViewType.Undefined or ViewType.DrawingSheet))
            .Select(v => new NamedItem(v.Id.Value, v.Name, Spaced(v.ViewType.ToString())));

    private static IEnumerable<NamedItem> FamilyTypes(Document document) =>
        new FilteredElementCollector(document)
            .WhereElementIsElementType()
            .OfType<ElementType>()
            .Where(t => t.Category is { CategoryType: CategoryType.Model or CategoryType.Annotation }
                && !string.IsNullOrEmpty(t.FamilyName))
            // Detail is the uniqueness scope (NameScope.UniqueWithinDetail): type names repeat across families.
            .Select(t => new NamedItem(t.Id.Value, t.Name, $"{t.Category.Name} · {t.FamilyName}"));

    private static IEnumerable<NamedItem> Rooms(Document document) =>
        new FilteredElementCollector(document)
            .OfCategory(BuiltInCategory.OST_Rooms)
            .WhereElementIsNotElementType()
            .OfType<Room>()
            // Room.Name is "name number"; the name alone is the ROOM_NAME parameter.
            .Select(r => new NamedItem(r.Id.Value, r.get_Parameter(BuiltInParameter.ROOM_NAME)?.AsString() ?? string.Empty, r.Number ?? string.Empty));

    private static IEnumerable<NamedItem> LineStyles(Document document)
    {
        var lines = document.Settings.Categories.get_Item(BuiltInCategory.OST_Lines);
        if (lines is null)
        {
            yield break;
        }

        foreach (Category sub in lines.SubCategories)
        {
            yield return new NamedItem(sub.Id.Value, sub.Name);
        }
    }

    private static IEnumerable<NamedItem> Worksets(Document document) =>
        document.IsWorkshared
            ? new FilteredWorksetCollector(document)
                .OfKind(WorksetKind.UserWorkset)
                .Select(w => new NamedItem(w.Id.IntegerValue, w.Name))
            : [];

    private static string ParameterKind(ParameterElement parameter) => parameter switch
    {
        SharedParameterElement => "Shared",
        GlobalParameter => "Global",
        _ => "Project",
    };

    /// <summary>"FloorPlan" → "Floor Plan".</summary>
    private static string Spaced(string pascal)
    {
        var text = new StringBuilder(pascal.Length + 4);
        for (var i = 0; i < pascal.Length; i++)
        {
            if (i > 0 && char.IsUpper(pascal[i]) && !char.IsUpper(pascal[i - 1]))
            {
                text.Append(' ');
            }

            text.Append(pascal[i]);
        }

        return text.ToString();
    }

    // ── Usage ────────────────────────────────────────────────────────────────

    /// <summary>
    /// For kinds that views reference without being deleted with them (filters, templates),
    /// how many views use each id. Built once per inspection, not once per item.
    /// </summary>
    private static Dictionary<long, int> UsageIndex(Document document, BulkTarget target)
    {
        var index = new Dictionary<long, int>();
        if (target is not (BulkTarget.Filters or BulkTarget.ViewTemplates))
        {
            return index;
        }

        foreach (var view in Of<View>(document))
        {
            IEnumerable<ElementId> used;
            try
            {
                used = target == BulkTarget.Filters
                    ? (view.AreGraphicsOverridesAllowed() ? view.GetFilters() : [])
                    : [view.ViewTemplateId];
            }
            catch (Autodesk.Revit.Exceptions.InvalidOperationException)
            {
                continue; // Views that cannot hold filters.
            }

            foreach (var id in used.Where(i => i != ElementId.InvalidElementId))
            {
                index[id.Value] = index.GetValueOrDefault(id.Value) + 1;
            }
        }

        return index;
    }

    private static ItemImpact Inspect(Document document, long id, Dictionary<long, int> usedBy)
    {
        var element = document.GetElement(new ElementId(id));
        if (element is null)
        {
            return ItemImpact.None;
        }

        // What Revit would delete with it, counting only what a user would recognise:
        // model and annotation elements, and views. Sketches and other internals are left out.
        var byCategory = new Dictionary<string, int>(StringComparer.CurrentCulture);
        var dependents = 0;
        foreach (var dependentId in element.GetDependentElements(null))
        {
            if (dependentId.Value == id || document.GetElement(dependentId) is not { } dependent)
            {
                continue;
            }

            string? label = dependent switch
            {
                View { IsTemplate: false } => "Views",
                _ when dependent.Category is { CategoryType: CategoryType.Model or CategoryType.Annotation } category => category.Name,
                _ => null,
            };
            if (label is not null)
            {
                dependents++;
                byCategory[label] = byCategory.GetValueOrDefault(label) + 1;
            }
        }

        var views = usedBy.GetValueOrDefault(id);
        if (dependents == 0 && views == 0)
        {
            return ItemImpact.None;
        }

        var parts = byCategory
            .OrderByDescending(p => p.Value)
            .Take(3)
            .Select(p => string.Create(CultureInfo.CurrentCulture, $"{p.Value} {p.Key}"))
            .ToList();
        if (byCategory.Count > 3)
        {
            parts.Add($"+{byCategory.Count - 3} more");
        }

        if (views > 0)
        {
            parts.Add($"used in {Plural.Of(views, "view")}");
        }

        return new ItemImpact(dependents, views, string.Join(", ", parts));
    }

    // ── Renaming ─────────────────────────────────────────────────────────────

    private static bool Rename(Document document, BulkTarget target, RenameStep step)
    {
        if (target == BulkTarget.Worksets)
        {
            WorksetTable.RenameWorkset(document, new WorksetId((int)step.Id), step.NewName);
            return true;
        }

        // For line styles the id is the subcategory's; it resolves to the element
        // that carries the name, the same way the pyRevit tool renamed them.
        var element = document.GetElement(new ElementId(step.Id));
        switch (element)
        {
            case null:
                return false;
            case Room room:
                return room.get_Parameter(BuiltInParameter.ROOM_NAME) is { IsReadOnly: false } name && name.Set(step.NewName);
            default:
                element.Name = step.NewName;
                return true;
        }
    }
}
