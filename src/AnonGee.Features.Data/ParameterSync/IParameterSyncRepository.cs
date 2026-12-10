using AnonGee.Core.ParameterSync;
using AnonGee.Core.Text;
using AnonGee.Revit.Documents;

namespace AnonGee.Features.Data.ParameterSync;

/// <summary>What can be exported from the active model.</summary>
/// <param name="Document">The model.</param>
/// <param name="ModelTitle">Its title, for the default file name.</param>
/// <param name="Schedules">Schedules that list elements, by view id.</param>
/// <param name="Categories">Categories that have elements, by category id; Detail is the count.</param>
public sealed record SyncSources(DocumentKey Document, string ModelTitle, IReadOnlyList<NamedItem> Schedules, IReadOnlyList<NamedItem> Categories);

/// <summary>A parameter the source's elements have.</summary>
/// <param name="Column">The column it would export as.</param>
/// <param name="Suggested">Ticked at first: a schedule field, or a user parameter of a category.</param>
public sealed record SyncParameterChoice(SyncColumn Column, bool Suggested);

/// <summary>What Apply did.</summary>
/// <param name="Written">Values written.</param>
/// <param name="Failures">One line per value Revit refused.</param>
/// <param name="Warnings">Revit warnings raised by the change (they never interrupt).</param>
public sealed record SyncApplyResult(int Written, IReadOnlyList<string> Failures, IReadOnlyList<string> Warnings);

/// <summary>Reads and writes parameter values for Parameter Sync. The view model uses only this interface.</summary>
public interface IParameterSyncRepository
{
    /// <summary>Lists the active model's schedules and categories.</summary>
    Task<SyncSources> LoadSourcesAsync();

    /// <summary>Lists every parameter the source's elements (and their types) have.</summary>
    /// <exception cref="ModelChangedException">The active model is not <paramref name="document"/>.</exception>
    Task<IReadOnlyList<SyncParameterChoice>> LoadParametersAsync(DocumentKey document, SyncSource source);

    /// <summary>Reads the source's elements with <paramref name="columns"/>, for export.</summary>
    /// <exception cref="ModelChangedException">The active model is not <paramref name="document"/>.</exception>
    Task<SyncTable> ReadAsync(DocumentKey document, SyncSource source, IReadOnlyList<SyncColumn> columns);

    /// <summary>
    /// Reads the model's values now for the elements and columns of an imported workbook; the
    /// columns come back in the workbook's order, resolved (scope, value type, unit).
    /// </summary>
    /// <exception cref="ModelChangedException">The active model is not <paramref name="document"/>.</exception>
    Task<SyncTable> ReadCurrentAsync(DocumentKey document, SyncImport import);

    /// <summary>Writes <paramref name="changes"/> in one transaction (one Undo), skipping any Revit refuses.</summary>
    /// <exception cref="ModelChangedException">The active model is not <paramref name="document"/>.</exception>
    Task<SyncApplyResult> ApplyAsync(DocumentKey document, IReadOnlyList<SyncChange> changes);
}
