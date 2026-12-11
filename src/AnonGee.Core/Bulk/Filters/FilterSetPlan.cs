namespace AnonGee.Core.Bulk.Filters;

/// <summary>What Bulk View Filters does with the ticked filters.</summary>
public enum FilterSetAction
{
    /// <summary>Add them to each view or template that lacks them.</summary>
    Add,

    /// <summary>Take them off each view or template that has them.</summary>
    Remove,
}

/// <summary>A view or view template, as far as its filters go.</summary>
/// <param name="Id">Element id.</param>
/// <param name="Filters">Its filters now, in Visibility/Graphics order.</param>
/// <param name="ControllingTemplate">
/// The name of the view's own template when that template controls filters (then a change to the
/// view itself would not show); null when nothing does, and always null for a template.
/// </param>
public sealed record FilterHolder(long Id, IReadOnlyList<long> Filters, string? ControllingTemplate = null);

/// <summary>What a run does to one view or template.</summary>
/// <param name="Id">Element id.</param>
/// <param name="After">Its filters after the run.</param>
/// <param name="Add">Filters to add.</param>
/// <param name="Remove">Filters to remove.</param>
/// <param name="State">Change, unchanged or skipped.</param>
/// <param name="Note">Why it is skipped.</param>
public sealed record FilterSetStep(
    long Id, IReadOnlyList<long> After, IReadOnlyList<long> Add, IReadOnlyList<long> Remove, ChangeState State, string Note = "");

/// <summary>The rules of Bulk View Filters: add or remove a set of filters on many views. Pure, so the preview is the run.</summary>
public static class FilterSetPlan
{
    /// <summary>Plans one view or template.</summary>
    /// <param name="holder">The view or template.</param>
    /// <param name="chosen">The ticked filters.</param>
    /// <param name="action">Add or remove.</param>
    /// <param name="fixTemplates">
    /// True when the user chose how to deal with a view whose template controls filters; false skips such views.
    /// </param>
    public static FilterSetStep For(FilterHolder holder, IReadOnlyCollection<long> chosen, FilterSetAction action, bool fixTemplates)
    {
        ArgumentNullException.ThrowIfNull(holder);
        ArgumentNullException.ThrowIfNull(chosen);
        if (holder.ControllingTemplate is { } template && !fixTemplates)
        {
            return new FilterSetStep(holder.Id, holder.Filters, [], [], ChangeState.Skip, $"Template \"{template}\" controls its filters");
        }

        var has = holder.Filters.ToHashSet();
        if (action == FilterSetAction.Add)
        {
            var add = chosen.Where(f => !has.Contains(f)).Distinct().ToList();
            return new FilterSetStep(holder.Id, [.. holder.Filters, .. add], add, [], add.Count == 0 ? ChangeState.Unchanged : ChangeState.Change);
        }

        var drop = chosen.Where(has.Contains).Distinct().ToList();
        var after = holder.Filters.Where(f => !drop.Contains(f)).ToList();
        return new FilterSetStep(holder.Id, after, [], drop, drop.Count == 0 ? ChangeState.Unchanged : ChangeState.Change);
    }
}
