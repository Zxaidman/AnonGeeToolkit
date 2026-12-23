using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using AnonGee.UI.Controls;
using AnonGee.UI.Themes;

namespace AnonGee.UI.Tests;

/// <summary>
/// Draws every tool window full of data (<see cref="SampleModel"/>) and checks its tables. An
/// empty table hides the faults a user meets first: half a check box, a tag cut to a sliver, a
/// drop-down one letter wide.
/// </summary>
public class FilledWindowTests
{
    public static TheoryData<string> Windows()
    {
        var data = new TheoryData<string>();
        foreach (var file in RepoFiles.ToolXaml().Where(static f => f.EndsWith("Window.xaml", StringComparison.Ordinal)))
        {
            data.Add(file);
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(Windows))]
    public void No_table_cuts_its_columns(string file)
    {
        var problems = new List<string>();
        foreach (var variant in new[] { ThemeVariant.Light, ThemeVariant.Dark })
        {
            Sta.Run(() =>
            {
                AnonGeeTheme.Variant = variant;
                var window = (Window)XamlFile.Load(file);
                window.DataContext = SampleModel.For(file);
                Offscreen.Show(window, Offscreen.Desktop, shown =>
                {
                    var content = Assert.IsAssignableFrom<FrameworkElement>(shown.Content);
                    var tabs = Descendants<TabControl>(content).FirstOrDefault();
                    for (var tab = 0; tab < (tabs?.Items.Count ?? 1); tab++)
                    {
                        if (tabs is not null)
                        {
                            tabs.SelectedIndex = tab;
                            shown.UpdateLayout();
                            Sta.Pump();
                        }

                        problems.AddRange(Descendants<DataGrid>(content).Where(static g => g.IsVisible).SelectMany(CutColumns));
                        Snapshots.Save(content, $"_Filled.{Path.GetFileNameWithoutExtension(file)}{(tab == 0 ? string.Empty : $"-{tab + 1}")}.{variant}");
                    }
                });
            });
        }

        Assert.True(problems.Count == 0, string.Join(Environment.NewLine, problems));
    }

    [Fact]
    public void A_squeezed_table_scrolls_instead_of_cutting_its_columns() => Sta.Run(() =>
    {
        AnonGeeTheme.Variant = ThemeVariant.Light;
        var grid = new DataGrid { AutoGenerateColumns = false, CanUserAddRows = false, Width = 260, Height = 120 };
        grid.Columns.Add(new CheckColumn { Checked = new System.Windows.Data.Binding(nameof(Row.Ticked)) });
        grid.Columns.Add(new DataGridTextColumn { Header = "Level name", Width = new DataGridLength(1, DataGridLengthUnitType.Star), Binding = new System.Windows.Data.Binding(nameof(Row.Name)) });
        grid.Columns.Add(new DataGridTextColumn { Header = "State", Width = DataGridLength.Auto, Binding = new System.Windows.Data.Binding(nameof(Row.State)) });
        grid.Columns.Add(new DataGridTextColumn { Header = "Elevation", Width = new DataGridLength(90), Binding = new System.Windows.Data.Binding(nameof(Row.Name)) });
        grid.ItemsSource = new[] { new Row { Name = "01 GROUND FLOOR LVL.", State = "In model, moved" } };

        Offscreen.Show(grid, inspect: _ =>
        {
            Assert.Empty(CutColumns(grid));
            Assert.Equal(CheckColumn.ColumnWidth, grid.Columns[0].ActualWidth, 1);
            var box = Assert.Single(Descendants<CheckBox>(grid));
            Assert.True(box.ActualWidth >= 16, $"the box got {box.ActualWidth}");
        });
    });

    private static IEnumerable<string> CutColumns(DataGrid grid)
    {
        foreach (var column in grid.Columns.Where(static c => c.Visibility == Visibility.Visible))
        {
            var name = column.Header as string ?? column.GetType().Name;
            if (column.Width.IsAuto && column.ActualWidth + 1 < Math.Min(column.Width.DesiredValue, 260))
            {
                yield return $"column \"{name}\" got {column.ActualWidth:0} of the {column.Width.DesiredValue:0} it needs";
            }

            if (column.Width.IsStar && column.ActualWidth < 60)
            {
                yield return $"column \"{name}\" is only {column.ActualWidth:0} wide";
            }
        }

        foreach (var header in Descendants<DataGridColumnHeader>(grid).Where(static h => h is { IsVisible: true, Column: not null }))
        {
            foreach (var text in Descendants<TextBlock>(header).Where(static t => t.IsVisible))
            {
                text.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                if (text.DesiredSize.Width > text.ActualWidth + 1)
                {
                    yield return $"header \"{text.Text}\" is cut";
                }
            }
        }
    }

    private static IEnumerable<T> Descendants<T>(DependencyObject root)
        where T : DependencyObject
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is T match)
            {
                yield return match;
            }

            foreach (var below in Descendants<T>(child))
            {
                yield return below;
            }
        }
    }

    private sealed class Row
    {
        public string Name { get; set; } = string.Empty;

        public string State { get; set; } = string.Empty;

        public bool Ticked { get; set; } = true;
    }
}
