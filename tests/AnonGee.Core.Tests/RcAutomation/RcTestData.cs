using AnonGee.Core.RcAutomation;
using AnonGee.Core.Structural;

namespace AnonGee.Core.Tests.RcAutomation;

/// <summary>Helpers ported from tests/test_rc_automation.py.</summary>
internal static class RcTestData
{
    public static readonly string RepositoryRoot = FindRoot();

    public static readonly string Fixtures = Path.Combine(RepositoryRoot, "tests", "fixtures", "rc_automation");

    /// <summary>A CSV string as rows, as the Python tests' <c>grid()</c>.</summary>
    public static IReadOnlyList<IReadOnlyList<string>> Grid(string text) =>
        text.Trim('\n', '\r').Split('\n').Select(line => (IReadOnlyList<string>)SplitCsv(line.TrimEnd('\r'))).ToList();

    /// <summary>The sample workbook from the CSV fixtures, one grid per sheet.</summary>
    public static Dictionary<string, IReadOnlyList<IReadOnlyList<string>>> FixtureGrids()
    {
        var grids = new Dictionary<string, IReadOnlyList<IReadOnlyList<string>>>(StringComparer.Ordinal);
        foreach (var name in new[] { "FOOTING_TYPES", "FOOTING_REBAR", "FOOTING_PLACEMENT", "COLUMN_TYPES", "COLUMN_REBAR", "COLUMN_PLACEMENT" })
        {
            grids[name] = File.ReadAllLines(Path.Combine(Fixtures, name + ".csv")).Select(l => (IReadOnlyList<string>)SplitCsv(l)).ToList();
        }

        return grids;
    }

    /// <summary>A workbook that validates clean, so a test can break one thing at a time.</summary>
    public static Dictionary<string, IReadOnlyList<IReadOnlyList<string>>> MinimalGrids(params (string Sheet, string Csv)[] overrides)
    {
        var grids = new Dictionary<string, IReadOnlyList<IReadOnlyList<string>>>(StringComparer.Ordinal)
        {
            ["FOOTING_TYPES"] = Grid("""
                UNITS,mm
                TypeMark,Length,Width,Thickness,CoverTop,CoverBottom,CoverSide
                F1,3000,3000,900,50,75,50
                """),
            ["FOOTING_REBAR"] = Grid("""
                TypeMark,Layer,Direction,Diameter,Count,Spacing,ShapeCode
                F1,B1,X,16,15,200,21
                """),
            ["COLUMN_TYPES"] = Grid("""
                TypeMark,Width,Depth,Cover
                C1,400,400,40
                """),
            ["COLUMN_REBAR"] = Grid("""
                TypeMark,BarRole,Diameter,Count,Spacing,ShapeCode
                C1,Main,20,8,,00
                C1,Tie,10,,200,51
                """),
            ["FOOTING_PLACEMENT"] = Grid("""
                Mark,TypeMark,X,Y,Level
                F1-A1,F1,0,0,Foundation
                """),
            ["COLUMN_PLACEMENT"] = Grid("""
                Mark,TypeMark,X,Y,BaseLevel,TopLevel
                C1-A1,C1,0,0,Foundation,Level 1
                """),
        };
        foreach (var (sheet, csv) in overrides)
        {
            grids[sheet] = Grid(csv);
        }

        return grids;
    }

    public static (WorkbookData Data, List<ScheduleIssue> Issues) Validate(RcMode mode = RcMode.CreateAll, params (string Sheet, string Csv)[] overrides)
    {
        var (data, parse) = ScheduleReader.ParseGrids(MinimalGrids(overrides), mode: mode);
        return (data, [.. parse, .. ScheduleValidator.Validate(data, mode)]);
    }

    public static List<ScheduleIssue> Errors(IEnumerable<ScheduleIssue> issues) => issues.Where(i => i.Severity == IssueSeverity.Error).ToList();

    public static List<ScheduleIssue> Warnings(IEnumerable<ScheduleIssue> issues) => issues.Where(i => i.Severity == IssueSeverity.Warning).ToList();

    public static string Messages(IEnumerable<ScheduleIssue> issues) => string.Join(" | ", issues);

    private static string[] SplitCsv(string line)
    {
        var cells = new List<string>();
        var cell = new System.Text.StringBuilder();
        var quoted = false;
        for (var i = 0; i < line.Length; i++)
        {
            var ch = line[i];
            if (quoted)
            {
                if (ch == '"' && i + 1 < line.Length && line[i + 1] == '"')
                {
                    cell.Append('"');
                    i++;
                }
                else if (ch == '"')
                {
                    quoted = false;
                }
                else
                {
                    cell.Append(ch);
                }
            }
            else if (ch == '"')
            {
                quoted = true;
            }
            else if (ch == ',')
            {
                cells.Add(cell.ToString());
                cell.Clear();
            }
            else
            {
                cell.Append(ch);
            }
        }

        cells.Add(cell.ToString());
        return [.. cells];
    }

    private static string FindRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "AnonGee.sln")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new InvalidOperationException("AnonGee.sln not found above the test assembly.");
    }
}
