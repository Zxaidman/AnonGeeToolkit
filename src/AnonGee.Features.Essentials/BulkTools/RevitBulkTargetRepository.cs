using AnonGee.Core.Diagnostics;
using AnonGee.Core.Results;
using AnonGee.Core.Text;
using AnonGee.Revit.Documents;
using AnonGee.Revit.Threading;
using Autodesk.Revit.DB;

namespace AnonGee.Features.Essentials.BulkTools;

/// <summary>Revit implementation of <see cref="IBulkTargetRepository"/>.</summary>
/// <remarks>
/// Ported from <c>lib/anongee_bulktools</c>. Every call goes through the dispatcher,
/// so it is safe from a modeless window. Each change is one transaction, named
/// "AnonGee · Delete Line Styles" and so on in Revit's Undo menu.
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
                .OrderBy(i => i.Name, StringComparer.CurrentCultureIgnoreCase)
                .ToList();
            return new BulkSnapshot(DocumentKey.Of(document), items);
        });

    /// <inheritdoc />
    public Task<OperationSummary> DeleteAsync(BulkTarget target, DocumentKey document, IReadOnlyCollection<long> ids)
    {
        ArgumentNullException.ThrowIfNull(ids);
        var info = BulkTargetInfo.For(target);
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
                        // Built-in, locked or in use: Revit refuses, the rest go ahead.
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
                        if (Rename(doc, step))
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
                        // Duplicate name or a system element Revit will not rename.
                        FileLog.Info($"Rename {info.Noun} '{step.OldName}' skipped: {ex.Message}");
                        skipped++;
                    }
                }

                return new OperationSummary(done, skipped);
            });
        });
    }

    private static IEnumerable<NamedItem> Collect(Document document, BulkTarget target) => target switch
    {
        BulkTarget.FillPatterns => NamedElements<FillPatternElement>(document),
        BulkTarget.LinePatterns => NamedElements<LinePatternElement>(document),
        BulkTarget.LineStyles => LineStyles(document),
        _ => throw new ArgumentOutOfRangeException(nameof(target), target, null),
    };

    private static IEnumerable<NamedItem> NamedElements<T>(Document document)
        where T : Element =>
        new FilteredElementCollector(document)
            .OfClass(typeof(T))
            .Cast<T>()
            .Where(e => !string.IsNullOrEmpty(e.Name))
            .Select(e => new NamedItem(e.Id.Value, e.Name));

    private static IEnumerable<NamedItem> LineStyles(Document document)
    {
        var lines = document.Settings.Categories.get_Item(BuiltInCategory.OST_Lines);
        if (lines is null)
        {
            yield break;
        }

        foreach (Category sub in lines.SubCategories)
        {
            if (!string.IsNullOrEmpty(sub.Name))
            {
                yield return new NamedItem(sub.Id.Value, sub.Name);
            }
        }
    }

    private static bool Rename(Document document, RenameStep step)
    {
        // For line styles the id is the subcategory's; it resolves to the element
        // that carries the name, the same way the pyRevit tool renamed them.
        var element = document.GetElement(new ElementId(step.Id));
        if (element is null)
        {
            return false;
        }

        element.Name = step.NewName;
        return true;
    }
}
