using AnonGee.Core.Elements;

namespace AnonGee.Core.Tests.Elements;

public class CadInstanceInfoTests
{
    [Theory]
    [InlineData("Ground floor.dwg", "dwg")]
    [InlineData("SITE.DXF", "dxf")]
    [InlineData("survey.v2.dgn", "dgn")]
    [InlineData("  model.skp ", "skp")]
    [InlineData("no extension", "")]
    [InlineData("trailing.", "")]
    [InlineData("", "")]
    [InlineData(null, "")]
    public void ExtensionOf_is_lower_case_without_the_dot(string? name, string expected) =>
        Assert.Equal(expected, CadInstanceInfo.ExtensionOf(name));

    [Fact]
    public void Texts_describe_kind_and_placement()
    {
        var import = new CadInstanceInfo(1, 2, "a.dwg", "dwg", false, true, 7, "Level 1", "Level 1", false, "");
        var link = import with { IsLinked = true, IsViewSpecific = false };

        Assert.Equal("Import", import.KindText);
        Assert.Equal("View: Level 1", import.PlacementText);
        Assert.Equal("Link", link.KindText);
        Assert.Equal("Model (3D)", link.PlacementText);
    }
}
