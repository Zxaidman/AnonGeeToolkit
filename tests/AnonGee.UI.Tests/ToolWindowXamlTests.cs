using System.IO.Packaging;

namespace AnonGee.UI.Tests;

/// <summary>
/// Every tool window and control loads and lays out with the theme. This is the check that
/// would have caught "'{DependencyProperty.UnsetValue}' is not a valid value for property
/// 'Background'" and "Initialization of 'System.Windows.Controls.DataGrid' threw an exception".
/// </summary>
public class ToolWindowXamlTests
{
    static ToolWindowXamlTests() => _ = PackUriHelper.UriSchemePack; // registers pack://

    public static TheoryData<string> Files()
    {
        var data = new TheoryData<string>();
        foreach (var file in RepoFiles.ToolXaml())
        {
            data.Add(file);
        }

        return data;
    }

    [Fact]
    public void Finds_the_tool_xaml() => Assert.True(Files().Count >= 20, "expected the tool windows under src/");

    [Theory]
    [MemberData(nameof(Files))]
    public void Loads_and_lays_out_offscreen(string file) => Sta.Run(() => Offscreen.Show(XamlFile.Load(file)));
}
