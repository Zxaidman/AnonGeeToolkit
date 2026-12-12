using AnonGee.Features.Bulk.Shared;
using AnonGee.UI.Bulk;

namespace AnonGee.Features.Bulk.ViewTemplateApply;

/// <summary>
/// Bulk View Template Apply: rules such as "Category is Floor Plan and Name contains FURN →
/// A-Furniture Plan" apply templates to the ticked views in one Undo.
/// </summary>
/// <remarks>
/// The list is the model's views; "Category" in a rule is the view type ("Floor Plan", "Section").
/// Adding or removing view filters is Bulk View Filters (3.1.0 moved it out of this tool).
/// </remarks>
public sealed partial class ViewTemplateApplyViewModel : RuleAssignViewModel
{
    private readonly IViewTemplateApplyRepository _repository;

    /// <summary>Creates the view model. Call <see cref="BulkToolViewModel.LoadCommand"/> to fill it.</summary>
    public ViewTemplateApplyViewModel(IViewTemplateApplyRepository repository, BulkKindPicker picker)
        : base("Bulk View Template Apply", picker, repository) =>
        _repository = repository ?? throw new ArgumentNullException(nameof(repository));

    /// <inheritdoc />
    protected override string Verb => "apply";

    /// <inheritdoc />
    protected override string ApplyVerb => "Apply template to";

    /// <inheritdoc />
    protected override async Task<string> ApplyPlanAsync()
    {
        var summary = await _repository.ApplyAsync(Document, Steps).ConfigureAwait(true);
        return summary.Describe("Applied templates to", "view", "template is for another view type");
    }
}
