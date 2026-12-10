using AnonGee.Core.Links;
using static AnonGee.Core.Tests.Links.LinkTestData;

namespace AnonGee.Core.Tests.Links;

public class LinkRulesTests
{
    [Theory]
    [InlineData(LinkStatus.Loaded, true)]
    [InlineData(LinkStatus.Unloaded, true)]
    [InlineData(LinkStatus.UnloadedForMe, true)]
    [InlineData(LinkStatus.NotFound, true)]
    [InlineData(LinkStatus.NeedsUpgrade, true)]
    [InlineData(LinkStatus.ClosedWorkset, false)]
    [InlineData(LinkStatus.Invalid, false)]
    public void Revit_links_reload_unless_their_workset_is_closed_or_invalid(LinkStatus status, bool expected)
    {
        Assert.Equal(expected, LinkRules.Can(LinkAction.Reload, Link(status: status), isWorkshared: false));
    }

    [Fact]
    public void Nested_links_cannot_be_changed_at_all()
    {
        var nested = Link(nested: true);

        foreach (var action in Enum.GetValues<LinkAction>())
        {
            Assert.Equal("nested links are changed from their parent link", LinkRules.WhyNot(action, nested, isWorkshared: true));
        }
    }

    [Fact]
    public void Cad_links_cannot_be_unloaded_through_the_api()
    {
        var dwg = Link("Site.dwg", LinkKind.Cad);

        Assert.Equal("the Revit API cannot unload CAD links", LinkRules.WhyNot(LinkAction.Unload, dwg, isWorkshared: true));
        Assert.Equal("the Revit API cannot unload CAD links", LinkRules.WhyNot(LinkAction.UnloadForMe, dwg, isWorkshared: true));
        Assert.True(LinkRules.Can(LinkAction.Reload, dwg, isWorkshared: false));
    }

    [Theory]
    [InlineData("Site.dwg", true)]
    [InlineData("SITE.DWG", true)]
    [InlineData("Survey.dgn", false)]
    [InlineData("Massing.skp", false)]
    public void Only_dwg_links_reload_from_a_new_file(string name, bool expected)
    {
        Assert.Equal(expected, LinkRules.Can(LinkAction.ReloadFrom, Link(name, LinkKind.Cad), isWorkshared: false));
    }

    [Fact]
    public void Imports_cannot_be_loaded_but_can_be_pinned_and_hidden()
    {
        var import = Link("Logo.dwg", LinkKind.Cad, LinkStatus.Imported, path: string.Empty);

        Assert.Equal("imported, not linked", LinkRules.WhyNot(LinkAction.Reload, import, false));
        Assert.Equal("imported, not linked", LinkRules.WhyNot(LinkAction.ReloadFrom, import, false));
        Assert.True(LinkRules.Can(LinkAction.Pin, import, false));
        Assert.True(LinkRules.Can(LinkAction.Hide, import, false));
    }

    [Fact]
    public void Unload_for_me_needs_a_workshared_model_and_a_loaded_link()
    {
        Assert.Equal("the model is not workshared", LinkRules.WhyNot(LinkAction.UnloadForMe, Link(), isWorkshared: false));
        Assert.Null(LinkRules.WhyNot(LinkAction.UnloadForMe, Link(), isWorkshared: true));
        Assert.Equal("not loaded", LinkRules.WhyNot(LinkAction.UnloadForMe, Link(status: LinkStatus.Unloaded), isWorkshared: true));
        Assert.Equal("not loaded", LinkRules.WhyNot(LinkAction.Unload, Link(status: LinkStatus.NotFound), isWorkshared: true));
    }

    [Theory]
    [InlineData(2, 0, LinkAction.Pin, null)]
    [InlineData(2, 1, LinkAction.Pin, null)]
    [InlineData(2, 2, LinkAction.Pin, "already pinned")]
    [InlineData(2, 0, LinkAction.Unpin, "already unpinned")]
    [InlineData(2, 1, LinkAction.Unpin, null)]
    [InlineData(0, 0, LinkAction.Pin, "not placed")]
    public void Pin_and_unpin_apply_when_some_instance_would_change(int instances, int pinned, LinkAction action, string? expected)
    {
        Assert.Equal(expected, LinkRules.WhyNot(action, Link(instances: instances, pinned: pinned, inView: 0), false));
    }

    [Theory]
    [InlineData(2, 0, LinkAction.Hide, null)]
    [InlineData(2, 2, LinkAction.Hide, "already hidden")]
    [InlineData(2, 0, LinkAction.Show, "already shown")]
    [InlineData(2, 1, LinkAction.Show, null)]
    [InlineData(0, 0, LinkAction.Hide, "not in the active view")]
    public void Hide_and_show_count_only_instances_the_view_can_change(int inView, int hidden, LinkAction action, string? expected)
    {
        Assert.Equal(expected, LinkRules.WhyNot(action, Link(instances: 2, inView: inView, hidden: hidden), false));
    }

    [Theory]
    [InlineData(LinkAction.Reload, LinkKind.Revit, true)]
    [InlineData(LinkAction.ReloadFrom, LinkKind.Revit, true)]
    [InlineData(LinkAction.Unload, LinkKind.Revit, true)]
    [InlineData(LinkAction.UnloadForMe, LinkKind.Revit, true)]
    [InlineData(LinkAction.Pin, LinkKind.Revit, false)]
    [InlineData(LinkAction.Hide, LinkKind.Revit, false)]
    [InlineData(LinkAction.Reload, LinkKind.Cad, false)]
    [InlineData(LinkAction.ReloadFrom, LinkKind.Cad, false)]
    public void Only_revit_link_loading_clears_undo(LinkAction action, LinkKind kind, bool expected)
    {
        Assert.Equal(expected, LinkRules.ClearsUndo(action, kind));
    }

    [Fact]
    public void Every_status_has_a_label()
    {
        foreach (var status in Enum.GetValues<LinkStatus>())
        {
            Assert.False(string.IsNullOrWhiteSpace(LinkRules.Label(status)));
        }

        Assert.Equal("Unloaded for me", LinkRules.Label(LinkStatus.UnloadedForMe));
    }

    [Fact]
    public void Summary_counts_kinds_and_problems()
    {
        LinkInfo[] links =
        [
            Link("A.rvt"),
            Link("B.rvt", status: LinkStatus.NotFound),
            Link("C.dwg", LinkKind.Cad),
        ];

        Assert.Equal("2 Revit links · 1 CAD file · 1 needs attention", LinkRules.Summarise(links));
        Assert.Equal("0 Revit links · 0 CAD files", LinkRules.Summarise([]));
    }

    [Theory]
    [InlineData(LinkKind.Revit, "Revit model|*.rvt")]
    [InlineData(LinkKind.Cad, "AutoCAD drawing|*.dwg")]
    public void File_filter_matches_the_kind(LinkKind kind, string expected)
    {
        Assert.Equal(expected, LinkRules.FileFilter(kind));
    }

    [Fact]
    public void Filter_combines_kind_and_problems()
    {
        var revitMissing = Link("A.rvt", status: LinkStatus.NotFound);
        var revitOk = Link("B.rvt");
        var cadOk = Link("C.dwg", LinkKind.Cad);

        Assert.True(LinkFilter.All.Matches(cadOk));
        Assert.False(new LinkFilter(LinkKind.Revit, false).Matches(cadOk));
        Assert.True(new LinkFilter(LinkKind.Revit, true).Matches(revitMissing));
        Assert.False(new LinkFilter(LinkKind.Revit, true).Matches(revitOk));
        Assert.False(new LinkFilter(null, true).Matches(cadOk));
    }
}
