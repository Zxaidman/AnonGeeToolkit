using AnonGee.Core.Sheets;
using AnonGee.Revit.Documents;

namespace AnonGee.Features.Documentation.SheetManager;

/// <summary>The model as Sheet Manager sees it: the catalog for the sheet list, the sheets for alignment.</summary>
/// <param name="Document">The model it came from; every write checks it.</param>
/// <param name="Catalog">Sheets, title blocks, views and parameter names.</param>
/// <param name="Sheets">Every sheet with its viewports, in natural number order.</param>
public sealed record SheetManagerSnapshot(DocumentKey Document, SheetCatalog Catalog, IReadOnlyList<SheetViewports> Sheets);

/// <summary>What applying a sheet list did.</summary>
/// <param name="Created">New sheets.</param>
/// <param name="Updated">Existing sheets that changed.</param>
/// <param name="ViewsPlaced">Views and schedules put on sheets.</param>
/// <param name="Failures">Rows or parts of rows Revit refused, as "A101: reason".</param>
/// <param name="Crowded">Sheets whose new views did not fit the drawing area (laid out from the top).</param>
public sealed record SheetApplyResult(int Created, int Updated, int ViewsPlaced, IReadOnlyList<string> Failures, IReadOnlyList<string> Crowded);

/// <summary>What aligning viewports did.</summary>
/// <param name="Moved">Viewports moved.</param>
/// <param name="AlreadyAligned">Viewports already in place.</param>
/// <param name="Skipped">Viewports that could not be aligned (gone, or no model origin).</param>
public sealed record AlignResult(int Moved, int AlreadyAligned, int Skipped);

/// <summary>Everything Sheet Manager reads from or writes to the model.</summary>
/// <remarks>
/// Every call runs in Revit's API context through the dispatcher and returns plain data, so the
/// window stays modeless and the view models are tested without Revit. Each write is one
/// transaction: one Ctrl+Z undoes it.
/// </remarks>
public interface ISheetManagerRepository
{
    /// <summary>Reads the active model.</summary>
    Task<SheetManagerSnapshot> LoadAsync();

    /// <summary>Applies the rows that <see cref="SheetPlanItem.WillApply"/> in one transaction.</summary>
    /// <exception cref="ModelChangedException">The active model is not <paramref name="document"/>.</exception>
    Task<SheetApplyResult> ApplyAsync(DocumentKey document, IReadOnlyList<SheetPlanItem> items);

    /// <summary>Moves each target viewport so its <paramref name="anchor"/> matches the reference's, in one transaction.</summary>
    /// <exception cref="ModelChangedException">The active model is not <paramref name="document"/>.</exception>
    Task<AlignResult> AlignAsync(DocumentKey document, long referenceViewportId, IReadOnlyList<long> targetViewportIds, ViewportAnchor anchor);
}

/// <summary>Reads and writes sheet list workbooks (Excel).</summary>
public interface ISheetListWorkbook
{
    /// <summary>The worksheets of <paramref name="path"/>, in workbook order.</summary>
    IReadOnlyList<string> SheetNames(string path);

    /// <summary>Reads one worksheet as a sheet list.</summary>
    /// <exception cref="AnonGee.Core.Tables.TableFormatException">No header row with Sheet Number and Sheet Name.</exception>
    SheetList Read(string path, string? worksheet);

    /// <summary>Writes the model's sheets as a sheet list that imports back unchanged.</summary>
    void Write(string path, SheetCatalog catalog);
}
