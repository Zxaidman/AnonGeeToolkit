using AnonGee.Features.Bulk.Shared;
using AnonGee.UI.Bulk;

namespace AnonGee.Features.Bulk.WorksetAssign;

/// <summary>
/// Bulk Workset Assign: rules such as "Category is Walls and Level is Level 1 → Workset
/// Architecture" move the ticked elements to worksets in one Undo.
/// </summary>
public sealed class WorksetAssignViewModel(IWorksetAssignRepository repository, BulkKindPicker picker)
    : RuleAssignViewModel("Bulk Workset Assign", picker, repository)
{
    private readonly IWorksetAssignRepository _repository = repository ?? throw new ArgumentNullException(nameof(repository));

    /// <inheritdoc />
    protected override string Verb => "move";

    /// <inheritdoc />
    protected override async Task<string> ApplyPlanAsync()
    {
        var summary = await _repository.ApplyAsync(Document, Steps).ConfigureAwait(true);
        return summary.Describe("Moved", Info.Noun, "workset fixed by Revit or borrowed");
    }
}
