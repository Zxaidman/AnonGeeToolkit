using AnonGee.Core.Text;

namespace AnonGee.Core.Bulk.Numbering;

/// <summary>The order Bulk Renumber numbers items in.</summary>
public enum NumberingOrder
{
    /// <summary>The order of the list in the window (as loaded or as searched).</summary>
    AsListed,

    /// <summary>By current number, naturally (A2 before A10).</summary>
    ByCurrent,

    /// <summary>By name, naturally.</summary>
    ByName,

    /// <summary>Left to right, then bottom to top (plan X, then Y).</summary>
    LeftToRight,

    /// <summary>Top to bottom, then left to right (plan Y descending, then X).</summary>
    TopToBottom,

    /// <summary>By level elevation, then left to right.</summary>
    ByLevel,
}

/// <summary>One item Bulk Renumber can number.</summary>
/// <param name="Id">Element id.</param>
/// <param name="Name">Name the user recognises: room name, sheet name, door type.</param>
/// <param name="Current">Its number now (sheet number, room number, mark, grid or level name).</param>
/// <param name="X">Plan position X (any unit); 0 when it has none.</param>
/// <param name="Y">Plan position Y.</param>
/// <param name="Elevation">Level elevation, for ByLevel.</param>
/// <param name="Level">Level name, shown in the preview.</param>
public sealed record NumberedItem(long Id, string Name, string Current, double X = 0, double Y = 0, double Elevation = 0, string Level = "");

/// <summary>One number change.</summary>
/// <param name="Id">Element id.</param>
/// <param name="OldValue">Number now.</param>
/// <param name="NewValue">Number after the run.</param>
public sealed record NumberStep(long Id, string OldValue, string NewValue);

/// <summary>
/// What Bulk Renumber will do: the ordered items, their new numbers, and any clash with a number
/// that stays. Preview and run share this plan.
/// </summary>
public sealed class RenumberPlan
{
    /// <summary>Positions closer than this count as the same row or column when sorting by position.</summary>
    public const double RowTolerance = 0.5;

    private RenumberPlan(IReadOnlyList<NumberStep> steps, IReadOnlyList<PreviewRow> rows, bool needsTwoPhase)
    {
        Steps = steps;
        Rows = rows;
        NeedsTwoPhase = needsTwoPhase;
    }

    /// <summary>The changes to make, in order.</summary>
    public IReadOnlyList<NumberStep> Steps { get; }

    /// <summary>Every selected item, for the preview.</summary>
    public IReadOnlyList<PreviewRow> Rows { get; }

    /// <summary>
    /// True when a new number is the current number of another item in the run (A101 ↔ A102):
    /// the runner must first move every item to a temporary number, then to its final one,
    /// because Revit refuses a duplicate sheet number even for a moment.
    /// </summary>
    public bool NeedsTwoPhase { get; }

    /// <summary>Puts <paramref name="items"/> in <paramref name="order"/>; AsListed keeps their order.</summary>
    public static IReadOnlyList<NumberedItem> Sort(IEnumerable<NumberedItem> items, NumberingOrder order)
    {
        ArgumentNullException.ThrowIfNull(items);
        var list = items.ToList();
        // Snap positions to the tolerance so items on one row sort by the other axis, not by noise.
        static double Snap(double v) => Math.Round(v / RowTolerance) * RowTolerance;
        return order switch
        {
            NumberingOrder.AsListed => list,
            NumberingOrder.ByCurrent => list.OrderBy(i => i.Current, NaturalComparer.Instance).ToList(),
            NumberingOrder.ByName => list.OrderBy(i => i.Name, NaturalComparer.Instance).ToList(),
            NumberingOrder.LeftToRight => list.OrderBy(i => Snap(i.X)).ThenBy(i => Snap(i.Y)).ToList(),
            NumberingOrder.TopToBottom => list.OrderByDescending(i => Snap(i.Y)).ThenBy(i => Snap(i.X)).ToList(),
            NumberingOrder.ByLevel => list.OrderBy(i => i.Elevation).ThenBy(i => Snap(i.X)).ThenBy(i => Snap(i.Y)).ToList(),
            _ => list,
        };
    }

    /// <summary>Builds the plan.</summary>
    /// <param name="all">Every item of the kind in the model; numbers outside the run count as taken.</param>
    /// <param name="selected">The items to number, already in numbering order.</param>
    /// <param name="template">How to build each number.</param>
    /// <param name="scope">Unique: a clash with a number that stays is a conflict. Free: clashes are allowed (room numbers, marks) and noted.</param>
    public static RenumberPlan Create(IEnumerable<NumberedItem> all, IReadOnlyList<NumberedItem> selected, NumberingTemplate template, NameScope scope)
    {
        ArgumentNullException.ThrowIfNull(all);
        ArgumentNullException.ThrowIfNull(selected);
        ArgumentNullException.ThrowIfNull(template);
        if (template.Error is { } error)
        {
            throw new ArgumentException(error, nameof(template));
        }

        var unique = scope != NameScope.Free;
        var inRun = selected.Select(i => i.Id).ToHashSet();
        var staying = new HashSet<string>(
            all.Where(i => !inRun.Contains(i.Id)).Select(i => i.Current.Trim()),
            StringComparer.OrdinalIgnoreCase);
        var currentInRun = new HashSet<string>(selected.Select(i => i.Current.Trim()), StringComparer.OrdinalIgnoreCase);

        var steps = new List<NumberStep>();
        var rows = new List<PreviewRow>();
        var twoPhase = false;
        for (var index = 0; index < selected.Count; index++)
        {
            var item = selected[index];
            var number = template.Format(index);
            if (string.Equals(number, item.Current, StringComparison.Ordinal))
            {
                rows.Add(new PreviewRow(item.Id, item.Name, item.Current, number, ChangeState.Unchanged, item.Level));
                continue;
            }

            if (staying.Contains(number))
            {
                if (unique)
                {
                    rows.Add(new PreviewRow(item.Id, item.Name, item.Current, number, ChangeState.Conflict, "Number used by an item not in this run"));
                    continue;
                }

                rows.Add(new PreviewRow(item.Id, item.Name, item.Current, number, ChangeState.Change, "Same number as another item"));
            }
            else
            {
                rows.Add(new PreviewRow(item.Id, item.Name, item.Current, number, ChangeState.Change, item.Level));
            }

            // A number another item of the run holds now: free once that one moves, but only
            // if the moves happen in two steps.
            if (currentInRun.Contains(number) && !string.Equals(number, item.Current.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                twoPhase = true;
            }

            steps.Add(new NumberStep(item.Id, item.Current, number));
        }

        return new RenumberPlan(steps, rows, twoPhase && unique);
    }

    /// <summary>
    /// A temporary number for the first phase of a two-phase run: unique per element and
    /// unlikely to exist in a model.
    /// </summary>
    public static string TemporaryValue(long id) => $"~anongee-{id}~";
}
