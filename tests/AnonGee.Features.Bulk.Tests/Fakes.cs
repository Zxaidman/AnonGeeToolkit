using AnonGee.Core.Bulk;
using AnonGee.Core.Bulk.Duplicate;
using AnonGee.Core.Bulk.Numbering;
using AnonGee.Core.Bulk.Parameters;
using AnonGee.Core.Bulk.Purge;
using AnonGee.Core.Results;
using AnonGee.Core.Settings;
using AnonGee.Core.Text;
using AnonGee.Features.Bulk.Duplicate;
using AnonGee.Features.Bulk.ParameterEdit;
using AnonGee.Features.Bulk.Purge;
using AnonGee.Features.Bulk.Renumber;
using AnonGee.Features.Bulk.Shared;
using AnonGee.Core.Bulk.Filters;
using AnonGee.Features.Bulk.ViewFilters;
using AnonGee.Features.Bulk.ViewTemplateApply;
using AnonGee.Features.Bulk.WorksetAssign;
using AnonGee.Revit.Documents;
using AnonGee.Revit.Views;
using AnonGee.UI.Bulk;

namespace AnonGee.Features.Bulk.Tests;

internal static class Fake
{
    public static readonly DocumentKey Model = new("Tower A", @"C:\Models\Tower A.rvt");

    /// <summary>A picker with <paramref name="kind"/> selected.</summary>
    public static BulkKindPicker Picker(BulkCapabilities capability, string kind, ISettingsStore? settings = null)
    {
        var picker = new BulkKindPicker(settings ?? new MemorySettings(), "Bulk.Test", BulkKinds.With(capability), [kind]);
        picker.Select(kind);
        return picker;
    }
}

internal sealed class MemorySettings : ISettingsStore
{
    private readonly Dictionary<string, object> _values = [];

    public T Load<T>(string key)
        where T : class, new() =>
        _values.TryGetValue(key, out var value) ? (T)value : new T();

    public void Save<T>(string key, T settings)
        where T : class =>
        _values[key] = settings;
}

internal sealed class FakeParameterEdit : IParameterEditRepository
{
    public List<NamedItem> Items { get; } = [];

    public List<ParameterTarget> Targets { get; } = [];

    public List<ParameterStep> Applied { get; } = [];

    public Task<BulkLoad<NamedItem>> LoadAsync(string kind) => Task.FromResult(new BulkLoad<NamedItem>(Fake.Model, Items));

    public Task<IReadOnlyList<string>> ParameterNamesAsync(DocumentKey document, IReadOnlyCollection<long> ids) =>
        Task.FromResult<IReadOnlyList<string>>(["Comments", "Mark"]);

    public List<IReadOnlyCollection<string>> Reads { get; } = [];

    public List<long> Selected { get; } = [];

    public Task<IReadOnlyList<ParameterTarget>> ReadAsync(DocumentKey document, IReadOnlyCollection<long> ids, string parameter, IReadOnlyCollection<string> fields)
    {
        Reads.Add(fields);
        return Task.FromResult<IReadOnlyList<ParameterTarget>>(Targets.Where(t => ids.Contains(t.Id)).ToList());
    }

    public Task<int> SelectAsync(DocumentKey document, IReadOnlyCollection<long> ids)
    {
        Selected.Clear();
        Selected.AddRange(ids);
        return Task.FromResult(ids.Count);
    }

    public Task<OperationSummary> ApplyAsync(DocumentKey document, string parameter, IReadOnlyCollection<ParameterStep> steps)
    {
        Applied.AddRange(steps);
        return Task.FromResult(new OperationSummary(steps.Count, 0));
    }
}

internal sealed class FakeRenumber : IRenumberRepository
{
    public List<NumberedItem> Items { get; } = [];

    public List<NumberStep> Applied { get; } = [];

    public bool? TwoPhase { get; private set; }

    public Task<BulkLoad<NumberedItem>> LoadAsync(string kind) => Task.FromResult(new BulkLoad<NumberedItem>(Fake.Model, Items.ToList()));

    public Task<OperationSummary> ApplyAsync(DocumentKey document, string kind, IReadOnlyList<NumberStep> steps, bool twoPhase)
    {
        Applied.AddRange(steps);
        TwoPhase = twoPhase;
        return Task.FromResult(new OperationSummary(steps.Count, 0));
    }
}

internal sealed class FakeDuplicate : IDuplicateRepository
{
    public List<NamedItem> Items { get; } = [];

    public Dictionary<(long Id, DuplicateMode Mode), string> Refusals { get; } = [];

    public List<DuplicateStep> Applied { get; } = [];

    public Task<DuplicateLoad> LoadAsync(string kind) =>
        Task.FromResult(new DuplicateLoad(Fake.Model, Items, Items.Select(i => i.Name).ToList(), Refusals));

    public Task<OperationSummary> ApplyAsync(DocumentKey document, DuplicateMode mode, IReadOnlyCollection<DuplicateStep> steps)
    {
        Applied.AddRange(steps);
        return Task.FromResult(new OperationSummary(steps.Count, 0));
    }
}

internal sealed class FakePurge : IPurgeRepository
{
    public List<PurgeCandidate> Candidates { get; } = [];

    public List<PurgeCandidate> Purged { get; } = [];

    public bool? LastDeep { get; private set; }

    public Task<BulkLoad<PurgeCandidate>> LoadAsync(string kind, bool deep)
    {
        LastDeep = deep;
        return Task.FromResult(new BulkLoad<PurgeCandidate>(Fake.Model, Candidates.Where(c => deep || c.Pass == 1).ToList()));
    }

    public Task<OperationSummary> ApplyAsync(DocumentKey document, string kind, IReadOnlyCollection<PurgeCandidate> candidates)
    {
        Purged.AddRange(candidates);
        return Task.FromResult(new OperationSummary(candidates.Count, 0));
    }
}

/// <summary>Shared by the two rule-assign fakes.</summary>
internal abstract class FakeRuleAssign : IRuleAssignReader
{
    public List<ElementFacts> Facts { get; } = [];

    public List<NamedItem> Targets { get; } = [];

    public Dictionary<long, AssignCurrent> Current { get; } = [];

    public List<AssignStep> Applied { get; } = [];

    public Task<AssignLoad> LoadAsync(string kind) => Task.FromResult(new AssignLoad(
        Fake.Model, Facts.Select(f => new NamedItem(f.Id, f.Name)).ToList(), Targets, Current));

    public Task<IReadOnlyList<ElementFacts>> FactsAsync(DocumentKey document, IReadOnlyCollection<long> ids, IReadOnlyCollection<string> parameters) =>
        Task.FromResult<IReadOnlyList<ElementFacts>>(Facts.Where(f => ids.Contains(f.Id)).ToList());

    protected Task<OperationSummary> Record(IReadOnlyCollection<AssignStep> steps)
    {
        Applied.AddRange(steps);
        return Task.FromResult(new OperationSummary(steps.Count, 0));
    }
}

internal sealed class FakeWorksets : FakeRuleAssign, IWorksetAssignRepository
{
    public Task<OperationSummary> ApplyAsync(DocumentKey document, IReadOnlyCollection<AssignStep> steps) => Record(steps);
}

internal sealed class FakeTemplates : FakeRuleAssign, IViewTemplateApplyRepository
{
    public Task<OperationSummary> ApplyAsync(DocumentKey document, IReadOnlyCollection<AssignStep> steps) => Record(steps);
}

internal sealed class FakeViewFilters : IViewFiltersRepository
{
    public List<NamedItem> Items { get; } = [];

    public List<NamedItem> Filters { get; } = [];

    public Dictionary<long, FilterHolder> Holders { get; } = [];

    public List<FilterSetStep> Applied { get; } = [];

    public ViewTemplateFix? Fix { get; private set; }

    public Task<ViewFiltersLoad> LoadAsync(string kind) => Task.FromResult(new ViewFiltersLoad(Fake.Model, Items, Filters, Holders));

    public Task<OperationSummary> ApplyAsync(DocumentKey document, IReadOnlyCollection<FilterSetStep> steps, ViewTemplateFix templateFix)
    {
        Fix = templateFix;
        Applied.AddRange(steps);
        return Task.FromResult(new OperationSummary(steps.Count, 0));
    }
}
