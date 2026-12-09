using AnonGee.Core.Results;
using AnonGee.Core.Text;
using AnonGee.Features.Essentials.BulkTools;
using AnonGee.Revit.Documents;
using AnonGee.UI.Windows;

namespace AnonGee.Features.Essentials.Tests;

/// <summary>An in-memory model with one list of names.</summary>
internal sealed class FakeRepository(params string[] names) : IBulkTargetRepository
{
    public static readonly DocumentKey Model = new("Tower A", @"C:\Models\Tower A.rvt");

    public List<NamedItem> Items { get; } = names.Select((n, i) => new NamedItem(i + 1, n)).ToList();

    public List<long> Deleted { get; } = [];

    public List<RenameStep> Renamed { get; } = [];

    public DocumentKey ActiveModel { get; set; } = Model;

    public Task<BulkSnapshot> LoadAsync(BulkTarget target) =>
        Task.FromResult(new BulkSnapshot(ActiveModel, Items.OrderBy(i => i.Name, StringComparer.OrdinalIgnoreCase).ToList()));

    public Task<OperationSummary> DeleteAsync(BulkTarget target, DocumentKey document, IReadOnlyCollection<long> ids)
    {
        if (document != ActiveModel)
        {
            throw new ModelChangedException();
        }

        Deleted.AddRange(ids);
        Items.RemoveAll(i => ids.Contains(i.Id));
        return Task.FromResult(new OperationSummary(ids.Count, 0));
    }

    public Task<OperationSummary> RenameAsync(BulkTarget target, DocumentKey document, IReadOnlyCollection<RenameStep> steps)
    {
        if (document != ActiveModel)
        {
            throw new ModelChangedException();
        }

        Renamed.AddRange(steps);
        foreach (var step in steps)
        {
            var index = Items.FindIndex(i => i.Id == step.Id);
            Items[index] = Items[index] with { Name = step.NewName };
        }

        return Task.FromResult(new OperationSummary(steps.Count, 0));
    }
}

/// <summary>Answers every confirmation with a fixed choice.</summary>
internal sealed class FakeDialogs(bool answer) : IDialogService
{
    public int Asked { get; private set; }

    public bool ConfirmWarning(string title, string message)
    {
        Asked++;
        return answer;
    }
}
