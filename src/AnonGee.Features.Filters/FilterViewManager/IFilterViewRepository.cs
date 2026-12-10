using AnonGee.Core.Filters;
using AnonGee.Revit.Documents;

namespace AnonGee.Features.Filters.FilterViewManager;

/// <summary>What the window learns from reading the model.</summary>
/// <param name="Document">The model read.</param>
/// <param name="Categories">Built-in model categories, by name.</param>
/// <param name="View">The active view, "Name [ViewType]".</param>
/// <param name="CanIsolate">Whether the active view can take an isolate.</param>
/// <param name="Why">Why not.</param>
/// <param name="ProjectPath">The project rules file beside the model; null for a model never saved.</param>
/// <param name="Revit">The Revit version, for the diagnostics.</param>
/// <param name="Workshared">Whether the model is workshared.</param>
public sealed record ModelInfo(DocumentKey Document, IReadOnlyList<string> Categories, string View, bool CanIsolate, string Why,
    string? ProjectPath, string Revit, bool Workshared);

/// <summary>What the rule editor offers for the ticked categories.</summary>
/// <param name="Families">Family names.</param>
/// <param name="Types">Type names (within the family, when one is chosen).</param>
/// <param name="Parameters">Parameters, each marked filterable or not.</param>
public sealed record Cascade(IReadOnlyList<string> Families, IReadOnlyList<string> Types, IReadOnlyList<OfferedParameter> Parameters);

/// <summary>A count, select or isolate: how many, and how many the whole model holds.</summary>
/// <param name="Count">Matched (or isolated, or selected) in the active view.</param>
/// <param name="InModel">Matched in the whole model; null when not measured.</param>
/// <param name="Message">Why nothing happened, or "".</param>
/// <param name="Replaced">An isolate already standing was replaced.</param>
public sealed record RuleOutcome(int Count, int? InModel, string Message = "", bool Replaced = false);

/// <summary>Everything Filter View Manager and its pane ask of the model.</summary>
public interface IFilterViewRepository
{
    /// <summary>Reads the active model: categories, active view, project store path.</summary>
    Task<ModelInfo> ReadModelAsync();

    /// <summary>Families, types and parameters of the categories.</summary>
    Task<Cascade> CascadeAsync(DocumentKey document, IReadOnlyCollection<string> categories, string? family);

    /// <summary>Types of the categories within <paramref name="family"/>.</summary>
    Task<IReadOnlyList<string>> TypesAsync(DocumentKey document, IReadOnlyCollection<string> categories, string? family);

    /// <summary>Counts the rule's matches in the active view; <paramref name="deep"/> also counts the whole model.</summary>
    Task<RuleOutcome> CountAsync(DocumentKey document, FilterRule rule, bool deep);

    /// <summary>Isolates the rule's matches in the active view. <paramref name="document"/> null: whatever model is active (the pane).</summary>
    Task<RuleOutcome> IsolateAsync(DocumentKey? document, FilterRule rule);

    /// <summary>Puts the rule's matches into Revit's selection.</summary>
    Task<RuleOutcome> SelectAsync(DocumentKey document, FilterRule rule);

    /// <summary>Resets the active view's temporary isolate. <paramref name="document"/> null: whatever model is active.</summary>
    Task<(bool Ok, string Message)> ClearAsync(DocumentKey? document);

    /// <summary>Every view a rule could be isolated in.</summary>
    Task<IReadOnlyList<ViewEntry>> ViewsAsync(DocumentKey document);

    /// <summary>Isolates the rule in each view, each with its own matches, in one transaction.</summary>
    Task<(int Done, IReadOnlyList<ViewReport> Reports)> IsolateManyAsync(DocumentKey document, FilterRule rule, IReadOnlyList<long> viewIds);

    /// <summary>Creates a Revit view filter from the rule.</summary>
    Task<(long Id, string Why)> MakeFilterAsync(DocumentKey document, FilterRule rule, string name);

    /// <summary>The project rules path of the active model (null when unsaved or none open). For the pane.</summary>
    Task<string?> ActiveProjectPathAsync();

    /// <summary>Shows the dockable pane.</summary>
    Task ShowPaneAsync();
}
