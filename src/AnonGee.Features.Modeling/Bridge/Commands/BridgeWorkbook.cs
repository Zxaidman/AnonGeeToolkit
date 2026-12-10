using System.Text.Json.Nodes;
using AnonGee.Core.Bridge;
using AnonGee.Core.RcAutomation;
using AnonGee.Core.Structural;
using AnonGee.Excel;

namespace AnonGee.Features.Modeling.Bridge.Commands;

/// <summary>Every sheet of a workbook, read raw.</summary>
internal sealed record WorkbookGrids(IReadOnlyDictionary<string, IReadOnlyList<IReadOnlyList<string>>> Sheets, IReadOnlyList<BridgeFinding> Findings)
{
    /// <summary>The sheet names, sorted, as a sentence ("nothing" when there are none).</summary>
    public string Names() => Sheets.Count == 0 ? "nothing" : string.Join(", ", Sheets.Keys.Order(StringComparer.Ordinal));
}

/// <summary>What every bridge command reads first: the workbook the job names, and its unit.</summary>
/// <remarks>
/// Revit opens the workbook itself, with the same reader the RC Automation window uses, so an
/// .xlsx, a folder of .csv sheets and a single '#SHEET' text file all work, and the envelope
/// never carries rows that could disagree with the file.
/// </remarks>
internal static class BridgeWorkbook
{
    /// <summary>The job's workbook path ("" when it names none).</summary>
    public static string Path(JsonObject envelope) => BridgeEnvelope.Text(envelope, "workbook");

    /// <summary>The sheet the job asked for, else <paramref name="fallback"/>.</summary>
    public static string SheetName(JsonObject envelope, string fallback) =>
        BridgeEnvelope.Text(envelope, "sheet") is { Length: > 0 } named ? named : fallback;

    /// <summary>The unit the job says the sheets are in (mm unless it says m).</summary>
    public static SheetUnit Units(JsonObject envelope) =>
        SheetValues.NormaliseUnit(BridgeEnvelope.OptionText(envelope, "units"), SheetUnit.Millimetres);

    /// <summary>Whether this is a dry run. On unless the job switches it off.</summary>
    public static bool DryRun(JsonObject envelope) => BridgeEnvelope.OptionIsTrue(envelope, "dryRun", fallback: true);

    /// <summary>Reads every sheet. Never throws: a file that cannot be read is a finding.</summary>
    public static WorkbookGrids Read(string path)
    {
        var (grids, issues) = ScheduleReader.ReadGrids(path, WorkbookReader.ReadAll);
        return new WorkbookGrids(grids, BridgeFinding.FromIssues(issues));
    }
}
