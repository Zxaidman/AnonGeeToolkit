using AnonGee.Core.Filters;
using AnonGee.Revit.Documents;
using AnonGee.Revit.Selection;
using AnonGee.Revit.Threading;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using FilterRule = AnonGee.Core.Filters.FilterRule;

namespace AnonGee.Features.Filters.FilterViewManager;

/// <summary><see cref="IFilterViewRepository"/> over the live model, through <see cref="IRevitDispatcher"/>.</summary>
public sealed class RevitFilterViewRepository : IFilterViewRepository
{
    private readonly IRevitDispatcher _revit;

    /// <summary>Creates the repository.</summary>
    public RevitFilterViewRepository(IRevitDispatcher revit) =>
        _revit = revit ?? throw new ArgumentNullException(nameof(revit));

    /// <inheritdoc/>
    public Task<ModelInfo> ReadModelAsync() =>
        _revit.RunAsync(app =>
        {
            var doc = app.RequireActiveDocument();
            var view = doc.ActiveView;
            var (usable, why) = RevitIsolation.CanIsolate(view);
            var revit = string.Join(" / ", new[] { app.Application.VersionName, app.Application.VersionBuild }.Where(s => !string.IsNullOrEmpty(s)));
            return new ModelInfo(DocumentKey.Of(doc), RevitRuleQuery.Categories(doc), RevitIsolation.ViewLabel(view), usable, why,
                ProjectPathOf(doc), revit, doc.IsWorkshared);
        });

    /// <inheritdoc/>
    public Task<Cascade> CascadeAsync(DocumentKey document, IReadOnlyCollection<string> categories, string? family) =>
        _revit.RunAsync(app =>
        {
            var doc = app.RequireDocument(document);
            return new Cascade(RevitRuleQuery.Families(doc, categories), RevitRuleQuery.Types(doc, categories, family),
                RevitRuleQuery.Parameters(doc, categories));
        });

    /// <inheritdoc/>
    public Task<IReadOnlyList<string>> TypesAsync(DocumentKey document, IReadOnlyCollection<string> categories, string? family) =>
        _revit.RunAsync(app => RevitRuleQuery.Types(app.RequireDocument(document), categories, family));

    /// <inheritdoc/>
    public Task<RuleOutcome> CountAsync(DocumentKey document, FilterRule rule, bool deep) =>
        _revit.RunAsync(app =>
        {
            var doc = app.RequireDocument(document);
            Resolve(doc, rule);

            // The live count, fired as the rule is typed, stays view-only: the model-wide pass
            // reads a parameter per element, and typing is not the moment to pay for it.
            var count = RevitRuleQuery.MatchingIds(doc, doc.ActiveView, rule).Count;
            return new RuleOutcome(count, deep ? RevitRuleQuery.ModelCount(doc, doc.ActiveView, rule) : null);
        });

    /// <inheritdoc/>
    public Task<RuleOutcome> IsolateAsync(DocumentKey? document, FilterRule rule) =>
        _revit.RunAsync(app =>
        {
            var doc = document is null ? app.RequireActiveDocument() : app.RequireDocument(document);
            Resolve(doc, rule);
            var view = doc.ActiveView;
            var (count, message, replaced) = RevitIsolation.IsolateFresh(doc, view, () => RevitRuleQuery.MatchingIds(doc, view, rule));
            if (message.Length > 0)
            {
                return new RuleOutcome(0, null, message);
            }

            // After the isolate, deliberately: the model count does not scope to the view, so the
            // isolate does not change it, and asking first would pay for it even when Revit then
            // refused the isolate.
            return new RuleOutcome(count, RevitRuleQuery.ModelCount(doc, view, rule), string.Empty, replaced);
        });

    /// <inheritdoc/>
    public Task<RuleOutcome> SelectAsync(DocumentKey document, FilterRule rule) =>
        _revit.RunAsync(app =>
        {
            var doc = app.RequireDocument(document);
            Resolve(doc, rule);
            var matched = RevitRuleQuery.MatchingIds(doc, doc.ActiveView, rule);
            app.ActiveUIDocument.Select(matched.Select(id => new ElementId(id)));
            return new RuleOutcome(matched.Count, RevitRuleQuery.ModelCount(doc, doc.ActiveView, rule));
        });

    /// <inheritdoc/>
    public Task<(bool Ok, string Message)> ClearAsync(DocumentKey? document) =>
        _revit.RunAsync(app =>
        {
            var doc = document is null ? app.RequireActiveDocument() : app.RequireDocument(document);
            return RevitIsolation.Clear(doc, doc.ActiveView);
        });

    /// <inheritdoc/>
    public Task<IReadOnlyList<ViewEntry>> ViewsAsync(DocumentKey document) =>
        _revit.RunAsync(app =>
        {
            var doc = app.RequireDocument(document);
            return RevitRuleQuery.Views(doc, doc.ActiveView?.Id.Value);
        });

    /// <inheritdoc/>
    public Task<(int Done, IReadOnlyList<ViewReport> Reports)> IsolateManyAsync(DocumentKey document, FilterRule rule, IReadOnlyList<long> viewIds)
    {
        ArgumentNullException.ThrowIfNull(viewIds);
        return _revit.RunAsync(app =>
        {
            var doc = app.RequireDocument(document);
            Resolve(doc, rule);
            var views = viewIds.Select(id => doc.GetElement(new ElementId(id))).OfType<View>().ToList();

            // What matches is worked out PER VIEW: a plan and a section can show different
            // elements, and reusing one view's answer would isolate the wrong set elsewhere.
            return RevitIsolation.IsolateMany(doc, views, view => RevitRuleQuery.MatchingIds(doc, view, rule));
        });
    }

    /// <inheritdoc/>
    public Task<(long Id, string Why)> MakeFilterAsync(DocumentKey document, FilterRule rule, string name) =>
        _revit.RunAsync(app =>
        {
            var doc = app.RequireDocument(document);
            Resolve(doc, rule);
            return RevitViewFilterBuilder.Create(doc, rule, name);
        });

    /// <inheritdoc/>
    public Task<string?> ActiveProjectPathAsync() =>
        _revit.RunAsync(app => app.ActiveUIDocument?.Document is { } doc ? ProjectPathOf(doc) : null);

    /// <inheritdoc/>
    public Task ShowPaneAsync() =>
        _revit.RunAsync(app => app.GetDockablePane(FilterViewPane.PaneId).Show());

    // Beside the model file as Revit reports it (a workshared local's own folder), as in Python.
    private static string? ProjectPathOf(Document doc) => FilterRuleStore.ProjectPath(doc.PathName);

    private static void Resolve(Document doc, FilterRule rule)
    {
        var missing = RevitRuleQuery.Resolve(doc, rule);
        if (missing.Count > 0)
        {
            throw new InvalidOperationException(string.Join("; ", missing));
        }
    }
}
