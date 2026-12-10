using AnonGee.Core.Links;
using AnonGee.Revit.Documents;
using AnonGee.Revit.Views;

namespace AnonGee.Features.Essentials.LinkManager;

/// <summary>Every link in the active model, plus what the window needs to know about the model and view.</summary>
/// <param name="Document">The model the list belongs to.</param>
/// <param name="IsWorkshared">True for a workshared model (enables "Unload for me").</param>
/// <param name="ViewName">The active view's name, for the visibility card.</param>
/// <param name="Category">The Revit Links category in the active view.</param>
/// <param name="Links">Revit links, then CAD files.</param>
public sealed record LinkSnapshot(
    DocumentKey Document,
    bool IsWorkshared,
    string ViewName,
    LinksCategoryState Category,
    IReadOnlyList<LinkInfo> Links);

/// <summary>
/// Reads and changes links. The view model only talks to this interface, so it is tested
/// with a fake and never touches the Revit API.
/// </summary>
/// <remarks>
/// Every write checks it is still the model the list came from and re-checks
/// <see cref="LinkRules"/> against the model as it is now, skipping links that changed.
/// </remarks>
public interface ILinkRepository
{
    /// <summary>Lists every link in the active model.</summary>
    Task<LinkSnapshot> LoadAsync();

    /// <summary>Applies <paramref name="action"/> to the link types <paramref name="typeIds"/>.</summary>
    /// <exception cref="ModelChangedException">The active model is not <paramref name="document"/>.</exception>
    /// <exception cref="System.ArgumentException"><paramref name="action"/> is <see cref="LinkAction.ReloadFrom"/>; use <see cref="ReloadFromAsync"/>.</exception>
    Task<LinkBatchResult> RunAsync(LinkAction action, DocumentKey document, IReadOnlyCollection<long> typeIds);

    /// <summary>Loads one link from a new file.</summary>
    /// <exception cref="ModelChangedException">The active model is not <paramref name="document"/>.</exception>
    Task<LinkBatchResult> ReloadFromAsync(DocumentKey document, long typeId, string path);

    /// <summary>Hides or shows the Revit Links category in the active view, applying <paramref name="fix"/> first.</summary>
    /// <exception cref="ModelChangedException">The active model is not <paramref name="document"/>.</exception>
    Task SetLinksCategoryHiddenAsync(DocumentKey document, bool hidden, ViewTemplateFix fix);
}
