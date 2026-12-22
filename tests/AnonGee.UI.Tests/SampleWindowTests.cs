using System.Dynamic;
using System.IO;
using System.Windows;
using AnonGee.UI.Lists;
using AnonGee.UI.Status;
using AnonGee.UI.Themes;

namespace AnonGee.UI.Tests;

/// <summary>
/// Draws a few windows filled with believable data. Empty windows hide what goes wrong with
/// real ones: long names, columns of numbers, states, a half-ticked list. The data stands in for
/// each window's view model, property for property.
/// </summary>
public class SampleWindowTests
{
    public static TheoryData<string> Samples() => ["RenumberWindow", "LinkManagerWindow", "ModelHealthWindow", "RoundElementDistWindow"];

    [Theory]
    [MemberData(nameof(Samples))]
    public void Shows_real_looking_data(string window)
    {
        var file = RepoFiles.ToolXaml().Single(f => Path.GetFileNameWithoutExtension(f) == window);
        foreach (var variant in new[] { ThemeVariant.Light, ThemeVariant.Dark })
        {
            Sta.Run(() =>
            {
                AnonGeeTheme.Variant = variant;
                var loaded = (Window)XamlFile.Load(file);
                loaded.DataContext = Data(window);
                Offscreen.Show(loaded, Offscreen.Desktop, shown =>
                {
                    var content = Assert.IsAssignableFrom<FrameworkElement>(shown.Content);
                    Assert.True(content.ActualHeight > 0);
                    Snapshots.Save(content, $"_Sample.{window}.{variant}", scale: 2);
                });
            });
        }
    }

    private static ExpandoObject Data(string window) => window switch
    {
        "RenumberWindow" => Renumber(),
        "LinkManagerWindow" => Links(),
        "ModelHealthWindow" => Health(),
        "RoundElementDistWindow" => Distances(),
        _ => throw new ArgumentOutOfRangeException(nameof(window), window, "No sample data."),
    };

    private static ExpandoObject Renumber()
    {
        var sheets = new[]
        {
            ("A-101", "Ground floor plan"), ("A-102", "First floor plan"), ("A-103", "Second floor plan"), ("A-104", "Roof plan"),
            ("A-201", "North and south elevations"), ("A-202", "East and west elevations"), ("A-301", "Sections through stair and lift core"),
            ("S-101", "Foundation layout"), ("S-102", "Column layout"), ("S-201", "Reinforcement of the northern retaining wall"),
        };
        dynamic data = Frame("Renumber", StatusMessage.Info("Ready"));
        data.Info = new { Plural = "sheets" };
        dynamic picker = new ExpandoObject();
        var kind = new { Title = "Sheets" };
        picker.HasChoice = true;
        picker.View = new[] { kind };
        picker.Selected = kind;
        data.Picker = picker;
        data.List = List(sheets.Select((s, i) => new SelectableItem<string>(s.Item1, $"{s.Item1}  {s.Item2}", isChecked: i < 7)));
        data.HasTicked = true;
        data.CanTickSelection = true;
        data.ApplyText = "Renumber 6 sheets";
        data.Prefix = "A-";
        data.Start = "110";
        data.Step = "10";
        data.Digits = "3";
        data.Suffix = string.Empty;
        data.Sample = "A-110, A-120, A-130";
        data.Order = "ByCurrent";
        data.PreviewText = "6 will change, 1 conflict";
        data.Preview = sheets.Take(7).Select((s, i) => new
        {
            Name = s.Item2, Before = s.Item1, After = $"A-{110 + (i * 10)}",
            State = i == 4 ? "Conflict" : "Change", StateText = i == 4 ? "Conflict" : "Change", Note = i == 4 ? "A-150 is in use" : string.Empty,
        }).ToList();
        return data;
    }

    private static ExpandoObject Links()
    {
        var links = new[]
        {
            Link("Structure_R26.rvt", "Revit", "Loaded", 1, "Yes", @"\\server\project\03 Structure\Structure_R26.rvt"),
            Link("Mechanical and plumbing_R26.rvt", "Revit", "Loaded", 1, "Yes", @"\\server\project\04 MEP\Mechanical and plumbing_R26.rvt"),
            Link("Facade_R26.rvt", "Revit", "Not found", 2, "No", @"\\server\project\05 Facade\Facade_R26.rvt"),
            Link("Site survey.dwg", "CAD", "Loaded", 1, "No", @"\\server\project\01 Survey\Site survey.dwg"),
            Link("Ground floor grid.dwg", "CAD", "Loaded", 12, "Some", @"\\server\project\02 Architecture\Ground floor grid.dwg"),
            Link("Landscape.dwg", "CAD", "Unloaded", 1, "Yes", @"\\server\project\06 Landscape\Landscape.dwg"),
        };
        dynamic data = Frame("Link Manager", StatusMessage.Success("2 links reloaded"));
        data.Summary = "6 links, 2 need attention";
        data.CategoryButtonText = "Hide all links";
        data.KindFilter = "All";
        data.ProblemsOnly = false;
        data.ViewName = "Level 1";
        data.List = List(links);
        return data;
    }

    private static SelectableItem<LinkRow> Link(string name, string kind, string status, int count, string pinned, string path) =>
        new(new LinkRow(kind, status, status != "Loaded", count, pinned, "Yes"), name, path, isChecked: status != "Loaded");

    private static ExpandoObject Health()
    {
        dynamic data = Frame("Model Health", StatusMessage.Success("Model read in 4 seconds"));
        data.ScoreText = "72";
        data.RatingText = "Fair";
        data.ModelText = "Office tower.rvt";
        data.ReadText = "Read today at 10:42";
        data.Metrics = new[]
        {
            Metric("File size", "412 MB", "Watch"), Metric("Warnings", "1,284", "Poor"), Metric("In-place families", "9", "Good"),
            Metric("Imported CAD files", "14", "Watch"), Metric("Views not on sheets", "236", "Watch"), Metric("Unused families", "58", "Good"),
            Metric("Groups", "21", "Good"),
        };
        data.WarningsHeader = "Warnings (1,284)";
        data.InPlaceHeader = "In-place (9)";
        data.CadHeader = "CAD (14)";
        data.WarningGroups = new[]
        {
            Warning("Highlighted walls overlap", 512, 1024), Warning("There are identical instances in the same place", 301, 602),
            Warning("Room is not in a properly enclosed region", 188, 188), Warning("Elements have duplicate Mark values", 164, 420),
            Warning("Line is slightly off axis and may cause inaccuracies", 97, 97), Warning("Highlighted elements are joined but do not intersect", 22, 44),
        };
        return data;
    }

    private static ExpandoObject Distances()
    {
        dynamic data = Frame("Round Distances", StatusMessage.Info("3 of 8 distances are off"));
        data.SelectionText = "8 walls and columns";
        data.DatumOptions = new[] { "Nearest grid" };
        data.ReferenceOptions = new[] { "Centre line" };
        data.ModeOptions = new[] { "To a multiple" };
        data.IncrementOptions = new[] { "5 mm" };
        data.DatumIndex = data.ReferenceIndex = data.ModeIndex = data.IncrementIndex = 0;
        data.IsMultiple = true;
        data.IsDecimals = false;
        data.MaxShiftText = "10";
        data.AngleToleranceText = "0.5";
        data.PlaceDimensions = true;
        data.Groups = List(new[] { new SelectableItem<int>(1, "0° (east to west)", "5", true), new SelectableItem<int>(2, "90° (north to south)", "3", true) });
        data.Datums = new[] { "0°: Grid A     90°: Grid 1" };
        data.Rows = new[]
        {
            Distance("348211", "Walls", "0°", "", "3000.0", "3000", "0.0", "OK"), Distance("348216", "Walls", "0°", "S1", "4502.3", "4500", "-2.3", "Move"),
            Distance("348240", "Structural Columns", "0°", "S1", "7198.6", "7200", "+1.4", "Move"), Distance("351002", "Structural Columns", "90°", "", "12000.0", "12000", "0.0", "OK"),
            Distance("351010", "Walls", "90°", "", "15013.8", "15015", "+1.2", "Move"),
        };
        data.Fixes = List(new[]
        {
            new SelectableItem<int>(1, "Move set S1 (2 elements) by -2.3 mm", "0°", true), new SelectableItem<int>(2, "Move wall 351010 by +1.2 mm", "90°", true),
        });
        return data;
    }

    private static ExpandoObject Frame(string title, StatusMessage status)
    {
        dynamic data = new ExpandoObject();
        data.Title = title;
        data.Status = status;
        data.IsBusy = false;
        return data;
    }

    private static CheckList<T> List<T>(IEnumerable<SelectableItem<T>> rows)
    {
        var list = new CheckList<T>();
        list.Reset(rows, keepOrder: true);
        return list;
    }

    private static object Metric(string label, string value, string status) =>
        new { Label = label, ValueText = value, StatusText = status, GuideText = string.Empty, Rule = new { Advice = string.Empty } };

    private static object Warning(string text, int count, int elements) => new { Description = text, Count = count, ElementCount = elements };

    private static object Distance(string id, string category, string group, string joined, string current, string target, string delta, string status) =>
        new { GroupLabel = group, JoinedSet = joined, Row = new { Id = id, Category = category, CurrentText = current, TargetText = target, DeltaText = delta, StatusText = status } };

    private sealed record LinkRow(string KindLabel, string StatusLabel, bool HasProblem, int InstanceCount, string PinnedText, string InViewText);
}
