using AnonGee.Core.Text;

namespace AnonGee.Core.ParameterSync;

/// <summary>What the preview says about one edited cell (or one unmatched row).</summary>
public enum SyncChangeStatus
{
    /// <summary>Edited in Excel, unchanged in Revit since the export: will be written.</summary>
    Change,

    /// <summary>Edited in Excel and also changed in Revit since the export. Written only when ticked.</summary>
    Conflict,

    /// <summary>The new value does not fit the parameter (text in a number, an unknown element...).</summary>
    Invalid,

    /// <summary>Edited, but Revit will not set this parameter (formula, reporting, built-in).</summary>
    ReadOnly,

    /// <summary>The row's element is not in this model (deleted, or another model).</summary>
    MissingElement,

    /// <summary>Edited, but the element (or its type) has no parameter of that name.</summary>
    MissingParameter,
}

/// <summary>One line of the import preview.</summary>
/// <param name="SheetRow">1-based Excel row.</param>
/// <param name="UniqueId">Element key.</param>
/// <param name="ElementId">Element id (-1 when the element is missing).</param>
/// <param name="TargetId">The element written: the element itself, or its type for a type parameter.</param>
/// <param name="Label">Category and "Family: Type", for people.</param>
/// <param name="Column">The parameter, or null for a missing element.</param>
/// <param name="Current">The model's value now.</param>
/// <param name="New">The value in Excel.</param>
/// <param name="Status">What will happen.</param>
/// <param name="Note">Why, for anything but a plain change.</param>
/// <param name="Write">What to write; null when nothing can be.</param>
public sealed record SyncChange(
    int SheetRow,
    string UniqueId,
    long ElementId,
    long TargetId,
    string Label,
    SyncColumn? Column,
    string Current,
    string New,
    SyncChangeStatus Status,
    string Note,
    SyncWrite? Write)
{
    /// <summary>True when Apply can write it (changes, and conflicts the user ticks).</summary>
    public bool CanApply => Write is not null && Status is SyncChangeStatus.Change or SyncChangeStatus.Conflict;
}

/// <summary>The import preview: every difference between the workbook and the model.</summary>
/// <param name="Changes">Changes, conflicts and problems, in sheet order.</param>
/// <param name="Unchanged">Cells that already match the model.</param>
/// <param name="KeptFromModel">Cells left as they were in Excel but changed in Revit since: the model's value is kept.</param>
/// <param name="Warnings">Workbook and model notes.</param>
public sealed record SyncPlan(IReadOnlyList<SyncChange> Changes, int Unchanged, int KeptFromModel, IReadOnlyList<string> Warnings)
{
    /// <summary>Lines Apply writes by default.</summary>
    public int ChangeCount => Changes.Count(c => c.Status == SyncChangeStatus.Change);

    /// <summary>Lines that need a decision.</summary>
    public int ConflictCount => Changes.Count(c => c.Status == SyncChangeStatus.Conflict);

    /// <summary>Lines that cannot be written.</summary>
    public int ProblemCount => Changes.Count(c => !c.CanApply);

    /// <summary>"12 changes · 1 conflict · 2 problems".</summary>
    public string Summary =>
        $"{Plural.Of(ChangeCount, "change")} · {Plural.Of(ConflictCount, "conflict")} · {Plural.Of(ProblemCount, "problem")}";
}

/// <summary>
/// Compares an edited workbook with the model, three ways when the workbook has its export
/// baseline: what Excel says now, what the model says now, and what both said at export.
/// </summary>
/// <remarks>
/// <list type="table">
/// <item><term>Excel = model</term><description>nothing to do (also when the edit was already applied).</description></item>
/// <item><term>Excel = baseline</term><description>not edited; if Revit changed it since, Revit's value is kept.</description></item>
/// <item><term>model = baseline</term><description>a change: written on Apply.</description></item>
/// <item><term>all three differ</term><description>a conflict: shown, written only when ticked.</description></item>
/// </list>
/// Without a baseline every difference is a change. Type parameters are written once per type;
/// rows of one type that ask for different values are refused rather than letting the last row win.
/// </remarks>
public static class SyncDiff
{
    /// <summary>Builds the preview.</summary>
    /// <param name="import">The workbook.</param>
    /// <param name="current">The model's values for the workbook's elements, columns in <see cref="SyncImport.Columns"/> order.</param>
    public static SyncPlan Compare(SyncImport import, SyncTable current)
    {
        ArgumentNullException.ThrowIfNull(import);
        ArgumentNullException.ThrowIfNull(current);
        if (current.Columns.Count != import.Columns.Count)
        {
            throw new ArgumentException("The model's columns must line up with the workbook's.", nameof(current));
        }

        var warnings = new List<string>(import.Warnings);
        if (import.ModelTitle.Length > 0 && !string.Equals(import.ModelTitle, current.ModelTitle, StringComparison.Ordinal))
        {
            warnings.Add($"Exported from '{import.ModelTitle}' but '{current.ModelTitle}' is open. Only elements of this model are matched.");
        }

        var byUid = current.Rows.Where(r => r.UniqueId.Length > 0).GroupBy(r => r.UniqueId, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
        var byId = current.Rows.GroupBy(r => r.ElementId).ToDictionary(g => g.Key, g => g.First());

        var changes = new List<SyncChange>();
        int unchanged = 0, kept = 0;
        foreach (var row in import.Rows)
        {
            var model = row.UniqueId.Length > 0
                ? byUid.GetValueOrDefault(row.UniqueId)
                : row.ElementId is { } id ? byId.GetValueOrDefault(id) : null;
            if (model is null)
            {
                changes.Add(new SyncChange(row.SheetRow, row.UniqueId, row.ElementId ?? -1, -1, string.Empty, null, string.Empty, string.Empty,
                    SyncChangeStatus.MissingElement, "Not in this model (deleted, or exported from another model)", null));
                continue;
            }

            var label = model.Label.Length > 0 ? $"{model.Category} · {model.Label}" : model.Category;
            for (var c = 0; c < import.Columns.Count; c++)
            {
                var column = current.Columns[c];
                var cell = c < model.Cells.Count ? model.Cells[c] : SyncCell.Missing;
                var now = SyncValues.Format(SyncValues.ToCell(cell.Value));
                var wanted = row.Values[c];
                var before = row.Baseline?[c];
                var kind = column.Kind;

                if (SyncValues.Same(kind, wanted, now))
                {
                    unchanged++;
                    continue;
                }

                if (before is not null && SyncValues.Same(kind, wanted, before))
                {
                    kept++; // Not edited in Excel; Revit changed it since the export. Keep Revit's.
                    continue;
                }

                var target = column.IsType ? model.TypeId : model.ElementId;
                SyncChange Line(SyncChangeStatus status, string note, SyncWrite? write) =>
                    new(row.SheetRow, row.UniqueId, model.ElementId, target, label, column, now, wanted, status, note, write);

                if (cell.State == SyncCellState.Missing || target < 0)
                {
                    changes.Add(Line(SyncChangeStatus.MissingParameter, column.IsType ? "The element's type has no such parameter" : "The element has no such parameter", null));
                    continue;
                }

                if (cell.State == SyncCellState.ReadOnly)
                {
                    changes.Add(Line(SyncChangeStatus.ReadOnly, "Revit does not allow this parameter to be set", null));
                    continue;
                }

                var (write, error) = SyncValues.Plan(kind, wanted);
                if (write is null)
                {
                    changes.Add(Line(SyncChangeStatus.Invalid, error, null));
                    continue;
                }

                changes.Add(before is not null && !SyncValues.Same(kind, now, before)
                    ? Line(SyncChangeStatus.Conflict, $"Changed in Revit since the export (was '{before}')", write)
                    : Line(SyncChangeStatus.Change, column.IsType ? "Type parameter: every element of this type changes" : string.Empty, write));
            }
        }

        return new SyncPlan(MergeTypeWrites(changes), unchanged, kept, warnings);
    }

    /// <summary>
    /// A type parameter is one value per type: keep one line per type and parameter when the rows
    /// agree, and refuse them all when they ask for different values.
    /// </summary>
    private static List<SyncChange> MergeTypeWrites(List<SyncChange> changes)
    {
        var groups = changes
            .Where(c => c.CanApply && c.Column is { IsType: true })
            .GroupBy(c => (c.TargetId, c.Column!.Key))
            .Where(g => g.Count() > 1)
            .ToList();
        if (groups.Count == 0)
        {
            return changes;
        }

        var drop = new HashSet<SyncChange>(ReferenceEqualityComparer.Instance);
        var replace = new Dictionary<SyncChange, SyncChange>(ReferenceEqualityComparer.Instance);
        foreach (var group in groups)
        {
            var lines = group.ToList();
            var kind = lines[0].Column!.Kind;
            var agree = lines.All(l => SyncValues.Same(kind, l.New, lines[0].New));
            if (agree)
            {
                replace[lines[0]] = lines[0] with { Note = $"Type parameter: set once for the type ({Plural.Of(lines.Count, "row")} agree)" };
                foreach (var extra in lines.Skip(1))
                {
                    drop.Add(extra);
                }
            }
            else
            {
                var values = string.Join(", ", lines.Select(l => $"'{l.New}'").Distinct(StringComparer.Ordinal));
                foreach (var line in lines)
                {
                    replace[line] = line with { Status = SyncChangeStatus.Invalid, Write = null, Note = $"Rows of this type ask for different values ({values}); make them agree" };
                }
            }
        }

        return changes.Where(c => !drop.Contains(c)).Select(c => replace.GetValueOrDefault(c, c)).ToList();
    }
}
