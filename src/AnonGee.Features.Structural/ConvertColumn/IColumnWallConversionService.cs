using AnonGee.Core.ColumnWall;
using AnonGee.Core.Results;
using AnonGee.Revit.Documents;

namespace AnonGee.Features.Structural.ConvertColumn;

/// <summary>The columns and walls picked for conversion.</summary>
/// <param name="Document">The model.</param>
/// <param name="ElementIds">Structural columns and basic walls among the selection, in selection order.</param>
/// <param name="Ignored">Selected elements that are neither.</param>
public sealed record ColumnWallSelection(DocumentKey Document, IReadOnlyList<long> ElementIds, int Ignored);

/// <summary>What a conversion run did.</summary>
/// <param name="Report">Per-element results, the old-to-new id map and any group steps.</param>
/// <param name="Converted">Elements built.</param>
/// <param name="Attempted">Elements attempted.</param>
/// <param name="Guided">Guided group swaps waiting for Edit Group.</param>
public sealed record ColumnWallOutcome(RunReport Report, int Converted, int Attempted, IReadOnlyList<GroupGuideEntry> Guided);

/// <summary>
/// Model access for Convert Column. The window's view model uses only this interface, so it never
/// touches the Revit API and can be tested with a fake.
/// </summary>
public interface IColumnWallConversionService
{
    /// <summary>The selected columns and walls, or asks the user to pick some.</summary>
    /// <returns>Null when the user cancelled or picked nothing.</returns>
    Task<ColumnWallSelection?> SelectAsync();

    /// <summary>Plans the swap of <paramref name="elementIds"/>: target type, blockers, losses. Changes nothing.</summary>
    /// <exception cref="ModelChangedException">The active model is not <paramref name="document"/>.</exception>
    Task<IReadOnlyList<ColumnWallPlan>> PlanAsync(DocumentKey document, IReadOnlyList<long> elementIds, ColumnWallSettings settings);

    /// <summary>
    /// Saves the backup copy (when the settings ask for one), then converts
    /// <paramref name="elementIds"/> as one undo step. Each element is planned again first and
    /// skipped if it is now blocked; each runs in its own sub-transaction, so one failure rolls
    /// back that element only.
    /// </summary>
    /// <exception cref="ModelChangedException">The active model is not <paramref name="document"/>.</exception>
    /// <exception cref="System.InvalidOperationException">The backup could not be made; nothing was changed.</exception>
    Task<ColumnWallOutcome> ConvertAsync(DocumentKey document, IReadOnlyList<long> elementIds, ColumnWallSettings settings);

    /// <summary>Reads back where each guided group swap of <paramref name="document"/> stands.</summary>
    Task<IReadOnlyList<GroupGuideStatus>> CheckGuidedAsync(DocumentKey document, IReadOnlyList<GroupGuideEntry> entries);

    /// <summary>The active project model, or null when none is open.</summary>
    Task<DocumentKey?> ActiveDocumentAsync();

    /// <summary>Selects the elements with <paramref name="uniqueIds"/> in Revit (old or new members of guided swaps).</summary>
    Task SelectGuidedAsync(DocumentKey document, IReadOnlyList<string> uniqueIds);

    /// <summary>Deletes a guided swap's 3D view. False when it is already gone.</summary>
    /// <exception cref="System.InvalidOperationException">The view is the active view.</exception>
    Task<bool> DeleteGuideViewAsync(DocumentKey document, string viewUniqueId);
}
