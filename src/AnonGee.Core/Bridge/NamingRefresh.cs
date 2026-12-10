using AnonGee.Core.Structural;

namespace AnonGee.Core.Bridge;

/// <summary>
/// <c>naming.refresh</c>: make the NAMING sheet agree with itself again. Rewrites the Example,
/// Fields it may use and What it names columns from the Pattern beside them.
/// </summary>
/// <remarks>
/// <para>Ported from <c>commands/naming.py</c>. Not an Excel formula on purpose: the example is
/// produced by the same code that will produce the name (<see cref="NamingPatterns.Example"/>),
/// so the two cannot drift. Pattern is the one column a person owns and is never written.</para>
/// <para>Needs no document and writes nothing to Revit; it ignores Write? entirely.</para>
/// </remarks>
public static class NamingRefresh
{
    /// <summary>The columns this maintains.</summary>
    public static readonly IReadOnlyList<string> Columns = ["Example", "Fields it may use", "What it names"];

    /// <summary>Refreshes the NAMING sheet of <paramref name="sheets"/>. Only cells whose value differs are returned.</summary>
    public static CommandAnswer Run(IReadOnlyDictionary<string, IReadOnlyList<IReadOnlyList<string>>>? sheets, IEnumerable<BridgeFinding>? readFindings = null)
    {
        var findings = new List<BridgeFinding>(readFindings ?? []);
        BridgeFinding Finding(string severity, int? row, string message, string column = "") => new(severity, NamingPatterns.Sheet, row, column, message);
        var none = new Dictionary<string, object?> { ["read"] = 0, ["refreshed"] = 0 };

        var grid = WorkbookSheets.Sheet(sheets, NamingPatterns.Sheet);
        if (grid is null)
        {
            findings.Add(Finding("Error", null, $"this workbook has no {NamingPatterns.Sheet} sheet, so there is nothing to refresh"));
            return new CommandAnswer(none, findings, string.Empty);
        }

        var (patterns, issues) = NamingPatterns.Parse(grid);
        findings.AddRange(BridgeFinding.FromIssues(issues));

        var (headerAt, columns) = Header(grid);
        if (headerAt is null)
        {
            findings.Add(Finding("Error", null, $"the {NamingPatterns.Sheet} sheet has no Element and Pattern columns, so its rows cannot be found"));
            return new CommandAnswer(none, findings, string.Empty);
        }

        foreach (var name in Columns.Where(n => !columns.ContainsKey(ScheduleText.Fold(n))))
        {
            findings.Add(Finding("Info", headerAt + 1, $"there is no '{name}' column on this sheet, so that part was left alone. Add the column and run this again.", name));
        }

        var byFolded = NamingPatterns.Patterns.Keys.ToDictionary(ScheduleText.Fold, k => k, StringComparer.Ordinal);
        var keyAt = columns.GetValueOrDefault("element");
        var cells = new List<BridgeCell>();
        var read = 0;
        for (var index = headerAt.Value + 1; index < grid.Count; index++)
        {
            var raw = grid[index];
            var rowNumber = index + 1;
            if (!byFolded.TryGetValue(ScheduleText.Fold(At(raw, keyAt)), out var key))
            {
                continue;
            }

            read++;
            var wanted = new[]
            {
                ("Example", NamingPatterns.Example(patterns, key)),
                ("Fields it may use", string.Join(", ", NamingPatterns.Patterns[key].Fields.Select(f => "{" + f + "}"))),
                ("What it names", NamingPatterns.Patterns[key].Names),
            };
            foreach (var (name, value) in wanted)
            {
                if (!columns.TryGetValue(ScheduleText.Fold(name), out var at) || At(raw, at).Trim() == value.Trim())
                {
                    continue;
                }

                cells.Add(new BridgeCell(NamingPatterns.Sheet, rowNumber, at + 1, value));
            }
        }

        var note = cells.Count == 0 && read > 0
            ? $"{read} row(s) read and every one already agreed"
            : $"{read} row(s) read; {cells.Count} cell(s) refreshed";
        return new CommandAnswer(new Dictionary<string, object?> { ["read"] = read, ["refreshed"] = cells.Count }, findings, note, cells);
    }

    /// <summary>The header row (the first with Element and Pattern) and folded name to column index.</summary>
    public static (int? HeaderAt, IReadOnlyDictionary<string, int> Columns) Header(IReadOnlyList<IReadOnlyList<string>> grid)
    {
        ArgumentNullException.ThrowIfNull(grid);
        for (var index = 0; index < grid.Count; index++)
        {
            var columns = new Dictionary<string, int>(StringComparer.Ordinal);
            for (var column = 0; column < grid[index].Count; column++)
            {
                var folded = ScheduleText.Fold(grid[index][column]);
                if (folded.Length > 0)
                {
                    columns[folded] = column;
                }
            }

            if (columns.ContainsKey("element") && columns.ContainsKey("pattern"))
            {
                return (index, columns);
            }
        }

        return (null, new Dictionary<string, int>());
    }

    private static string At(IReadOnlyList<string> row, int? index) =>
        index is { } i && i >= 0 && i < row.Count ? row[i] ?? string.Empty : string.Empty;
}
