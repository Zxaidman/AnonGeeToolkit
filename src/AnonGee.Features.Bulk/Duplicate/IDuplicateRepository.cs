using AnonGee.Core.Bulk.Duplicate;
using AnonGee.Core.Results;
using AnonGee.Core.Text;
using AnonGee.Revit.Documents;

namespace AnonGee.Features.Bulk.Duplicate;

/// <summary>What Bulk Duplicate read from the model.</summary>
/// <param name="Document">The model, passed back on apply.</param>
/// <param name="Items">The views, sheets or templates, sorted by name.</param>
/// <param name="ExistingNames">Every name a copy must not take.</param>
/// <param name="Refusals">Why Revit cannot copy an item in a mode; items missing here can be copied.</param>
public sealed record DuplicateLoad(
    DocumentKey Document,
    IReadOnlyList<NamedItem> Items,
    IReadOnlyCollection<string> ExistingNames,
    IReadOnlyDictionary<(long Id, DuplicateMode Mode), string> Refusals);

/// <summary>Model access of Bulk Duplicate; the view model never touches the Revit API.</summary>
public interface IDuplicateRepository
{
    /// <summary>The items of <paramref name="kind"/>, the names in use, and what Revit refuses per mode.</summary>
    Task<DuplicateLoad> LoadAsync(string kind);

    /// <summary>Makes every copy of <paramref name="steps"/> in one transaction (one Undo).</summary>
    /// <exception cref="ModelChangedException">The active model is not <paramref name="document"/>.</exception>
    Task<OperationSummary> ApplyAsync(DocumentKey document, DuplicateMode mode, IReadOnlyCollection<DuplicateStep> steps);
}
