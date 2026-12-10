using System.Globalization;

namespace AnonGee.Core.Sheets;

/// <summary>What applying a row will do.</summary>
public enum SheetAction
{
    /// <summary>A new sheet is created.</summary>
    Create,

    /// <summary>An existing sheet gets a new name, title block, values or views.</summary>
    Update,

    /// <summary>The sheet already matches the row.</summary>
    Unchanged,

    /// <summary>The row exists in the model but updating is off.</summary>
    Skip,

    /// <summary>The row cannot be applied (no number, repeated number, unknown title block).</summary>
    Error,
}

/// <summary>How a row is applied.</summary>
public sealed record SheetPlanOptions
{
    /// <summary>Change sheets that already exist (name, title block, values, views). Off: only create.</summary>
    public bool UpdateExisting { get; init; } = true;

    /// <summary>Place the views listed in the Views column.</summary>
    public bool PlaceViews { get; init; } = true;

    /// <summary>Title block type for new sheets whose row names none; null creates them without one.</summary>
    public long? DefaultTitleBlockId { get; init; }
}

/// <summary>One parameter value to write.</summary>
/// <param name="Name">Parameter name, as the column header.</param>
/// <param name="OldValue">Value today (empty on a new sheet).</param>
/// <param name="NewValue">Value from the workbook.</param>
public sealed record ParameterChange(string Name, string OldValue, string NewValue);

/// <summary>What one workbook row will do.</summary>
public sealed record SheetPlanItem
{
    /// <summary>Workbook row (1-based).</summary>
    public required int SourceRow { get; init; }

    /// <summary>Sheet number.</summary>
    public required string Number { get; init; }

    /// <summary>Sheet name from the workbook.</summary>
    public required string Name { get; init; }

    /// <summary>The decision.</summary>
    public required SheetAction Action { get; init; }

    /// <summary>The sheet in the model, when it exists.</summary>
    public long? ExistingId { get; init; }

    /// <summary>The name to set; null keeps the current one.</summary>
    public string? NewName { get; init; }

    /// <summary>Title block type to create with or change to; null leaves it alone.</summary>
    public long? TitleBlockId { get; init; }

    /// <summary>Title block display name for the preview.</summary>
    public string TitleBlockName { get; init; } = string.Empty;

    /// <summary>Values to write.</summary>
    public IReadOnlyList<ParameterChange> Parameters { get; init; } = [];

    /// <summary>Views to put on the sheet.</summary>
    public IReadOnlyList<PlaceableView> ViewsToPlace { get; init; } = [];

    /// <summary>Why the row fails (Error) or what part of it is left out (any other action).</summary>
    public IReadOnlyList<string> Problems { get; init; } = [];

    /// <summary>True when the row is applied at all.</summary>
    public bool WillApply => Action is SheetAction.Create or SheetAction.Update;

    /// <summary>One line for the preview: what changes, then what is left out.</summary>
    public string Details
    {
        get
        {
            var parts = new List<string>();
            if (NewName is not null && Action == SheetAction.Update)
            {
                parts.Add($"name → {NewName}");
            }

            if (TitleBlockId is not null && TitleBlockName.Length > 0)
            {
                parts.Add(Action == SheetAction.Create ? TitleBlockName : $"title block → {TitleBlockName}");
            }

            if (Parameters.Count > 0)
            {
                parts.Add(Parameters.Count <= 3
                    ? string.Join(", ", Parameters.Select(p => $"{p.Name} = {p.NewValue}"))
                    : string.Create(CultureInfo.InvariantCulture, $"{Parameters.Count} values"));
            }

            if (ViewsToPlace.Count > 0)
            {
                parts.Add(ViewsToPlace.Count == 1
                    ? $"place {ViewsToPlace[0].Name}"
                    : string.Create(CultureInfo.InvariantCulture, $"place {ViewsToPlace.Count} views"));
            }

            parts.AddRange(Problems);
            return string.Join(" · ", parts);
        }
    }
}

/// <summary>The whole import, row by row, with counts for the preview header.</summary>
/// <param name="Items">One per workbook row, in workbook order.</param>
public sealed record SheetPlan(IReadOnlyList<SheetPlanItem> Items)
{
    /// <summary>Rows that will be applied.</summary>
    public IEnumerable<SheetPlanItem> ToApply => Items.Where(i => i.WillApply);

    /// <summary>How many rows have <paramref name="action"/>.</summary>
    public int Count(SheetAction action) => Items.Count(i => i.Action == action);
}

/// <summary>
/// Compares the sheet list with the model and decides, row by row, what applying it will do.
/// Pure: the same plan drives the preview and the transaction, so the preview is exactly what runs.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>Rows match sheets by number (case-insensitive, as Revit). Numbers are never changed.</item>
/// <item>Blank cells leave values alone, so a partial sheet list is safe.</item>
/// <item>A problem with one view or value is reported and the rest of the row still applies;
/// only a missing number, a repeated number or an unknown title block on a new sheet stop a row.</item>
/// <item>A view already on another sheet is not moved; a view two rows ask for goes to the first.</item>
/// </list>
/// </remarks>
public static class SheetPlanner
{
    /// <summary>Plans <paramref name="list"/> against <paramref name="catalog"/>.</summary>
    public static SheetPlan Plan(SheetList list, SheetCatalog catalog, SheetPlanOptions options)
    {
        ArgumentNullException.ThrowIfNull(list);
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(options);

        var seenNumbers = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var claimedViews = new Dictionary<long, string>();
        var items = new List<SheetPlanItem>(list.Rows.Count);
        foreach (var row in list.Rows)
        {
            items.Add(PlanRow(row, catalog, options, seenNumbers, claimedViews));
        }

        return new SheetPlan(items);
    }

    private static SheetPlanItem PlanRow(
        SheetRow row,
        SheetCatalog catalog,
        SheetPlanOptions options,
        Dictionary<string, int> seenNumbers,
        Dictionary<long, string> claimedViews)
    {
        var item = new SheetPlanItem { SourceRow = row.SourceRow, Number = row.Number, Name = row.Name, Action = SheetAction.Error };
        if (row.Number.Length == 0)
        {
            return item with { Problems = ["no sheet number"] };
        }

        if (!seenNumbers.TryAdd(row.Number, row.SourceRow))
        {
            return item with { Problems = [$"number repeats {SheetListFormat.RowLabel(seenNumbers[row.Number])}"] };
        }

        var existing = catalog.FindSheet(row.Number);
        if (existing is not null && !options.UpdateExisting)
        {
            return item with { Action = SheetAction.Skip, ExistingId = existing.Id, Problems = ["exists; updating is off"] };
        }

        var problems = new List<string>();

        // Name: a new sheet needs one; an existing sheet keeps its name when the cell is blank.
        string? newName = null;
        if (existing is null)
        {
            newName = row.Name.Length > 0 ? row.Name : null;
        }
        else if (row.Name.Length > 0 && !string.Equals(row.Name, existing.Name, StringComparison.Ordinal))
        {
            newName = row.Name;
        }

        // Title block.
        long? titleBlockId = null;
        var titleBlockName = string.Empty;
        if (row.TitleBlock.Length > 0)
        {
            var found = catalog.FindTitleBlock(row.TitleBlock, out var problem);
            if (found is null)
            {
                if (existing is null)
                {
                    return item with { Problems = [problem!] };
                }

                problems.Add(problem!);
            }
            else if (existing is null || existing.TitleBlockTypeId != found.Id)
            {
                titleBlockId = found.Id;
                titleBlockName = found.DisplayName;
            }
        }
        else if (existing is null && options.DefaultTitleBlockId is long fallback)
        {
            titleBlockId = fallback;
            titleBlockName = catalog.TitleBlocks.FirstOrDefault(t => t.Id == fallback)?.DisplayName ?? string.Empty;
        }

        if (existing is null && titleBlockId is null)
        {
            problems.Add("no title block");
        }

        // Values.
        var changes = new List<ParameterChange>();
        foreach (var (name, value) in row.Parameters)
        {
            if (value.Length == 0)
            {
                continue;
            }

            if (!catalog.ParameterNames.Contains(name))
            {
                problems.Add($"no parameter \"{name}\"");
                continue;
            }

            var old = existing?.Values.GetValueOrDefault(name) ?? string.Empty;
            if (!ValueText.SameValue(old, value))
            {
                changes.Add(new ParameterChange(name, old, value));
            }
        }

        // Views.
        var toPlace = options.PlaceViews ? PlanViews(row, existing, catalog, claimedViews, problems) : [];

        var changed = existing is null || newName is not null || titleBlockId is not null || changes.Count > 0 || toPlace.Count > 0;
        return item with
        {
            Action = existing is null ? SheetAction.Create : changed ? SheetAction.Update : SheetAction.Unchanged,
            ExistingId = existing?.Id,
            NewName = newName,
            TitleBlockId = titleBlockId,
            TitleBlockName = titleBlockName,
            Parameters = changes,
            ViewsToPlace = toPlace,
            Problems = problems,
        };
    }

    private static List<PlaceableView> PlanViews(
        SheetRow row,
        ExistingSheet? existing,
        SheetCatalog catalog,
        Dictionary<long, string> claimedViews,
        List<string> problems)
    {
        var onSheet = existing?.ViewIds.ToHashSet() ?? [];
        var result = new List<PlaceableView>();
        foreach (var text in row.Views)
        {
            var view = catalog.FindView(text, out var problem);
            if (view is null)
            {
                // "Level 1" names a floor and a ceiling plan, but one of them is already here: done.
                if (!catalog.ViewsNamed(text).Any(v => onSheet.Contains(v.Id)))
                {
                    problems.Add(problem!);
                }

                continue;
            }

            if (onSheet.Contains(view.Id))
            {
                continue; // Already there: nothing to do.
            }

            if (!view.CanRepeat)
            {
                if (view.OnSheet is not null)
                {
                    problems.Add($"{view.Name} is already on sheet {view.OnSheet}");
                    continue;
                }

                if (!claimedViews.TryAdd(view.Id, row.Number))
                {
                    problems.Add($"{view.Name} is already planned for sheet {claimedViews[view.Id]}");
                    continue;
                }
            }

            result.Add(view);
        }

        return result;
    }
}

/// <summary>Compares parameter values the way people read them.</summary>
public static class ValueText
{
    /// <summary>
    /// True when <paramref name="current"/> (as Revit shows it) and <paramref name="wanted"/> (as typed
    /// in Excel) mean the same: equal text, or equal numbers once a trailing unit is ignored
    /// ("1200 mm" and "1200"), so a round trip through Excel does not report false changes.
    /// </summary>
    public static bool SameValue(string? current, string? wanted)
    {
        var a = (current ?? string.Empty).Trim();
        var b = (wanted ?? string.Empty).Trim();
        if (string.Equals(a, b, StringComparison.Ordinal))
        {
            return true;
        }

        return LeadingNumber(a) is double x && LeadingNumber(b) is double y && Math.Abs(x - y) <= 1e-9 * Math.Max(1, Math.Abs(x))
            && SameUnit(a, b);
    }

    private static bool SameUnit(string a, string b)
    {
        var ua = Unit(a);
        var ub = Unit(b);
        return ua.Length == 0 || ub.Length == 0 || ua.Equals(ub, StringComparison.OrdinalIgnoreCase);
    }

    private static string Unit(string text) => text.TrimStart('-', '+').TrimStart("0123456789.,".ToCharArray()).Trim();

    private static double? LeadingNumber(string text)
    {
        var end = 0;
        while (end < text.Length && (char.IsDigit(text[end]) || text[end] is '.' or '-' or '+'))
        {
            end++;
        }

        if (end == 0)
        {
            return null;
        }

        var rest = text[end..].Trim();
        if (rest.Any(char.IsDigit))
        {
            return null; // "12 of 20", "1:100": not a number with a unit.
        }

        return double.TryParse(text[..end], NumberStyles.Float, CultureInfo.InvariantCulture, out var value) ? value : null;
    }
}
