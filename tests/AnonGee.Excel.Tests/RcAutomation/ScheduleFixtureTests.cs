using System.IO.Compression;
using AnonGee.Core.RcAutomation;
using AnonGee.Core.Structural;

namespace AnonGee.Excel.Tests.RcAutomation;

/// <summary>
/// Ported from EveryFormatTests and WorkbookFormatTests in tests/test_rc_automation.py: the same
/// schedule, in every format the tool accepts, has to become the same objects.
/// </summary>
public sealed class ScheduleFixtureTests
{
    private const string PushedWorkbook = "all-in-one xlsx sheet needed like this example.xlsx";

    private static readonly Dictionary<string, string> ContentTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        [".xlsx"] = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml",
        [".xlsm"] = "application/vnd.ms-excel.sheet.macroEnabled.main+xml",
    };

    private static readonly Lazy<string> Root = new(() =>
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "AnonGee.sln")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new InvalidOperationException("AnonGee.sln not found above " + AppContext.BaseDirectory);
    });

    private static string Fixtures => Path.Combine(Root.Value, "tests", "fixtures", "rc_automation");

    private static string Fixture(string name) => Path.Combine(Fixtures, name);

    private static (WorkbookData Data, IReadOnlyList<ScheduleIssue> Issues) Load(string path) =>
        ScheduleReader.Load(path, RcMode.CreateAll, WorkbookReader.ReadAll);

    private static List<ScheduleIssue> Errors(IEnumerable<ScheduleIssue> issues) => issues.Where(i => i.Severity == IssueSeverity.Error).ToList();

    private static List<ScheduleIssue> Warnings(IEnumerable<ScheduleIssue> issues) => issues.Where(i => i.Severity == IssueSeverity.Warning).ToList();

    private static string Messages(IEnumerable<ScheduleIssue> issues) => string.Join(" | ", issues.Select(i => i.Message));

    private static void Expect(WorkbookData data, IReadOnlyList<ScheduleIssue> issues, string label)
    {
        Assert.True(Errors(issues).Count == 0, label + ": " + Messages(issues));
        Assert.Equal(3, data.FootingTypes.Count);
        Assert.Equal(6, data.FootingPlacements.Count);
        Assert.Equal(7, data.ColumnRebar.Count);
        Assert.Equal(3000.0, data.FootingType("F1")!.LengthMm);
        Assert.Equal("mm", data.Units);
        var shaped = data.FootingPlacements.Where(p => p.HasOutline).ToList();
        Assert.Single(shaped);
        Assert.Equal(5, shaped[0].Outline!.Count);
    }

    [Theory]
    [InlineData("")]
    [InlineData("txt_sheets")]
    [InlineData("sample_schedule.csv")]
    [InlineData("sample_schedule.txt")]
    [InlineData("sample_schedule.xlsx")]
    [InlineData("sample_schedule.xlsm")]
    [InlineData("sample_schedule-R1.xlsm")]
    public void Every_format_reads_to_the_same_schedule(string name)
    {
        var (data, issues) = Load(name.Length == 0 ? Fixtures : Fixture(name));
        Expect(data, issues, name.Length == 0 ? "csv folder" : name);
    }

    [Fact]
    public void The_tab_separated_folder_carries_the_cover_sheet()
    {
        var (data, issues) = Load(Fixture("txt_sheets"));
        Assert.True(Warnings(issues).Count == 0, Messages(issues));
        Assert.Equal("Riverside Tower", data.Metadata.GetValueOrDefault("project"));
    }

    [Fact]
    public void The_xlsx_workbook_raises_no_warnings()
    {
        var (_, issues) = Load(Fixture("sample_schedule.xlsx"));
        Assert.True(Warnings(issues).Count == 0, Messages(issues));
    }

    [Fact]
    public void The_legacy_workbook_is_refused_with_the_fix()
    {
        // A genuine BIFF file saved by Excel: AnonGee.Excel cannot read .xls, so this is the refusal path.
        var (data, issues) = Load(Fixture("sample_schedule-R1.xls"));
        Assert.NotEmpty(Errors(issues));
        Assert.Contains("Save As", Errors(issues)[0].Message, StringComparison.Ordinal);
        Assert.True(data.IsEmpty());
    }

    [Fact]
    public void The_legacy_fixture_really_is_the_old_format()
    {
        var signature = new byte[8];
        using (var stream = File.OpenRead(Fixture("sample_schedule-R1.xls")))
        {
            stream.ReadExactly(signature);
        }

        Assert.Equal(new byte[] { 0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1 }, signature);
    }

    [Fact]
    public void The_workbook_pushed_from_revit_reads_and_warns_about_units()
    {
        var (data, issues) = Load(Fixture(PushedWorkbook));
        Assert.True(Errors(issues).Count == 0, Messages(issues));
        Assert.Equal(3, data.FootingTypes.Count);
        Assert.Equal(6, data.FootingPlacements.Count);
        Assert.Single(Warnings(issues), i => i.Message.Contains("UNITS", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("F1")]
    [InlineData("F2")]
    [InlineData("F3")]
    public void Text_and_numeric_cells_agree(string mark)
    {
        var pushed = Load(Fixture(PushedWorkbook)).Data.FootingType(mark)!;
        var generated = Load(Fixture("sample_schedule.xlsx")).Data.FootingType(mark)!;
        Assert.Equal(generated.LengthMm, pushed.LengthMm);
        Assert.Equal(generated.ThicknessMm, pushed.ThicknessMm);
    }

    [Fact]
    public void A_missing_workbook_is_a_sentence()
    {
        var (data, issues) = Load(Fixture("nope.xlsx"));
        Assert.Contains("not found", Errors(issues)[0].Message, StringComparison.Ordinal);
        Assert.True(data.IsEmpty());
    }

    private static string DeclaredType(string path)
    {
        using var archive = ZipFile.OpenRead(path);
        using var reader = new StreamReader(archive.GetEntry("[Content_Types].xml")!.Open());
        var text = reader.ReadToEnd();
        var index = text.IndexOf("PartName=\"/xl/workbook.xml\"", StringComparison.Ordinal);
        Assert.NotEqual(-1, index);
        var tail = text[index..];
        const string Key = "ContentType=\"";
        var start = tail.IndexOf(Key, StringComparison.Ordinal) + Key.Length;
        return tail[start..tail.IndexOf('"', start)];
    }

    private static IEnumerable<string> Workbooks() =>
        Directory.EnumerateFiles(Fixtures).Where(p => ContentTypes.ContainsKey(Path.GetExtension(p)));

    [Fact]
    public void Every_workbook_declares_the_type_its_extension_promises()
    {
        var checkedCount = 0;
        foreach (var path in Workbooks())
        {
            Assert.Equal(ContentTypes[Path.GetExtension(path)], DeclaredType(path));
            checkedCount++;
        }

        Assert.True(checkedCount >= 2, "no workbooks were checked");
    }

    [Fact]
    public void The_macro_enabled_file_is_not_just_the_xlsx_renamed() =>
        Assert.NotEqual(File.ReadAllBytes(Fixture("sample_schedule.xlsx")), File.ReadAllBytes(Fixture("sample_schedule.xlsm")));

    [Fact]
    public void The_generated_xlsm_matches_what_excel_itself_writes() =>
        Assert.Equal(DeclaredType(Fixture("sample_schedule-R1.xlsm")), DeclaredType(Fixture("sample_schedule.xlsm")));
}
