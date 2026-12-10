using AnonGee.Core.Structural;

namespace AnonGee.Core.Bridge;

/// <summary>
/// Finding sheets and INFO values in a workbook read as raw grids, the way a person would spell
/// them: case, spaces and underscores do not matter.
/// </summary>
/// <remarks>Ported from <c>commands/_sheets.py</c> and the INFO helpers of <c>commands/levels.py</c>.</remarks>
public static class WorkbookSheets
{
    /// <summary>The sheet of workbook-wide settings.</summary>
    public const string InfoSheet = "INFO";

    /// <summary>INFO key: what the survey point should read where the project base point reads zero.</summary>
    public const string SurveyKey = "SURVEY_OFFSET";

    /// <summary>INFO key: whether to move the survey point to match. Off unless it says so in as many words.</summary>
    public const string ApplySurveyKey = "APPLY_SURVEY_OFFSET";

    /// <summary>The named sheet, matched folded, or null.</summary>
    public static IReadOnlyList<IReadOnlyList<string>>? Sheet(IReadOnlyDictionary<string, IReadOnlyList<IReadOnlyList<string>>>? sheets, string wanted)
    {
        var folded = ScheduleText.Fold(wanted);
        foreach (var (name, grid) in sheets ?? new Dictionary<string, IReadOnlyList<IReadOnlyList<string>>>())
        {
            if (ScheduleText.Fold(name) == folded)
            {
                return grid;
            }
        }

        return null;
    }

    /// <summary>The INFO row for <paramref name="key"/> (a unit in brackets on the key is ignored), or null.</summary>
    public static IReadOnlyList<string>? InfoRow(IReadOnlyDictionary<string, IReadOnlyList<IReadOnlyList<string>>>? sheets, string key)
    {
        var info = Sheet(sheets, InfoSheet);
        if (info is null)
        {
            return null;
        }

        var wanted = ScheduleText.Fold(key);
        return info.FirstOrDefault(row => row.Count > 0 && ScheduleText.Fold(row[0].Split('(')[0]) == wanted);
    }

    /// <summary>One INFO value, or null when the key is absent.</summary>
    public static string? Info(IReadOnlyDictionary<string, IReadOnlyList<IReadOnlyList<string>>>? sheets, string key) =>
        InfoRow(sheets, key) is { } row ? (row.Count > 1 ? row[1] : null) : null;

    /// <summary>
    /// What INFO says the survey offset should be, in millimetres. The workbook's UNITS apply,
    /// unless the key itself names a unit ("SURVEY_OFFSET (m)").
    /// </summary>
    public static double? WantedSurveyOffsetMm(IReadOnlyDictionary<string, IReadOnlyList<IReadOnlyList<string>>>? sheets)
    {
        var row = InfoRow(sheets, SurveyKey);
        if (row is null || row.Count < 2)
        {
            return null;
        }

        var units = SheetValues.NormaliseUnit(Info(sheets, "UNITS"));
        if (SheetValues.UnitInHeader(row[0]) is { } declared)
        {
            units = declared;
        }

        return SheetValues.ToMm(SheetValues.Number(row[1]), units);
    }

    /// <summary>
    /// Whether the workbook asked for the survey point to be moved. Moving one re-coordinates a
    /// whole project, which a spreadsheet import must not decide it is helping with.
    /// </summary>
    public static bool ApplySurveyOffset(IReadOnlyDictionary<string, IReadOnlyList<IReadOnlyList<string>>>? sheets) =>
        ScheduleText.Fold(Info(sheets, ApplySurveyKey)) is "yes" or "y" or "true" or "1";

    /// <summary>"mm" or "m", as a note says it.</summary>
    public static string UnitText(SheetUnit unit) => unit == SheetUnit.Metres ? "m" : "mm";
}
