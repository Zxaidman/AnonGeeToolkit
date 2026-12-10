using AnonGee.Core.Bulk;
using AnonGee.Features.Bulk.Shared;
using AnonGee.Revit.Views;
using AnonGee.UI.Bulk;
using CommunityToolkit.Mvvm.ComponentModel;

namespace AnonGee.Features.Bulk.ViewTemplateApply;

/// <summary>
/// Bulk View Template Apply: rules such as "Category is Floor Plan and Name contains FURN →
/// A-Furniture Plan" apply templates to the ticked views, or add view filters to them, in one Undo.
/// </summary>
/// <remarks>
/// The drop-down picks what to assign (View Templates or View Filters); the list is always the
/// model's views. "Category" in a rule is the view type ("Floor Plan", "Section").
/// </remarks>
public sealed partial class ViewTemplateApplyViewModel : RuleAssignViewModel
{
    private readonly IViewTemplateApplyRepository _repository;

    /// <summary>Creates the view model. Call <see cref="BulkToolViewModel.LoadCommand"/> to fill it.</summary>
    public ViewTemplateApplyViewModel(IViewTemplateApplyRepository repository, BulkKindPicker picker)
        : base("Bulk View Template Apply", picker, repository)
    {
        _repository = repository ?? throw new ArgumentNullException(nameof(repository));
        Picker.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(BulkKindPicker.Selected))
            {
                OnPropertyChanged(nameof(IsFilters));
                OnPropertyChanged(nameof(TargetHeader));
            }
        };
    }

    /// <summary>
    /// Filters only: what to do with a view whose own template controls its filters. Skip by
    /// default, because both fixes change more than the ticked views or their look.
    /// </summary>
    [ObservableProperty]
    private ViewTemplateFix _templateFix = ViewTemplateFix.None;

    /// <summary>True when the rules add filters rather than apply templates.</summary>
    public bool IsFilters => Info.Key == BulkKinds.Filters;

    /// <summary>The rule card's target column header.</summary>
    public string TargetHeader => IsFilters ? "Add filter" : "Apply template";

    /// <inheritdoc />
    protected override string Verb => IsFilters ? "add" : "apply";

    /// <inheritdoc />
    protected override async Task<string> ApplyPlanAsync()
    {
        var summary = await _repository.ApplyAsync(Document, Info.Key, Steps, IsFilters ? TemplateFix : ViewTemplateFix.None).ConfigureAwait(true);
        return IsFilters
            ? summary.Describe("Added filters to", "view", "view type or template does not allow it")
            : summary.Describe("Applied templates to", "view", "template is for another view type");
    }
}
