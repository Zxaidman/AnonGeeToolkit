using AnonGee.Core.Links;
using AnonGee.Features.Essentials.LinkManager;
using AnonGee.Revit.Views;
using AnonGee.UI.Status;

namespace AnonGee.Features.Essentials.Tests;

public class LinkManagerViewModelTests
{
    private static LinkInfo Link(long id, string name, LinkKind kind = LinkKind.Revit, LinkStatus status = LinkStatus.Loaded,
        int instances = 1, int pinned = 0, int inView = 1, int hidden = 0) =>
        new(id, name, kind, status, $@"C:\Models\{name}", false,
            Enumerable.Range(1, instances).Select(i => id * 10 + i).ToList(), pinned, inView, hidden);

    private static async Task<(LinkManagerViewModel Vm, FakeLinkRepository Repo, ScriptedDialogs Dialogs)> LoadedAsync(params LinkInfo[] links)
    {
        var repo = new FakeLinkRepository(links.Length > 0 ? links :
        [
            Link(1, "Arch.rvt"),
            Link(2, "Struct.rvt", status: LinkStatus.NotFound),
            Link(3, "Site.dwg", LinkKind.Cad),
        ]);
        var dialogs = new ScriptedDialogs();
        var vm = new LinkManagerViewModel(repo, dialogs);
        await vm.LoadCommand.ExecuteAsync(null);
        return (vm, repo, dialogs);
    }

    private static void Tick(LinkManagerViewModel vm, params string[] names)
    {
        foreach (var row in vm.List.Items.Where(r => names.Contains(r.Label)))
        {
            row.IsChecked = true;
        }
    }

    [Fact]
    public async Task Load_lists_revit_and_cad_links_with_a_summary()
    {
        var (vm, _, _) = await LoadedAsync();

        Assert.Equal(["Arch.rvt", "Struct.rvt", "Site.dwg"], vm.List.Items.Select(i => i.Label));
        Assert.Equal("2 Revit links · 1 CAD file · 1 needs attention", vm.Summary);
        Assert.Equal(StatusKind.Info, vm.Status.Kind);
        Assert.Equal("Level 1", vm.ViewName);
    }

    [Fact]
    public async Task Chips_filter_by_kind_and_problems()
    {
        var (vm, _, _) = await LoadedAsync();

        vm.KindFilter = LinkKindFilter.Cad;
        Assert.Equal(["Site.dwg"], vm.List.View.Cast<UI.Lists.SelectableItem<LinkInfo>>().Select(r => r.Label));

        vm.KindFilter = LinkKindFilter.All;
        vm.ProblemsOnly = true;
        Assert.Equal(["Struct.rvt"], vm.List.View.Cast<UI.Lists.SelectableItem<LinkInfo>>().Select(r => r.Label));
    }

    [Fact]
    public async Task Buttons_follow_what_the_ticked_links_support()
    {
        var (vm, _, _) = await LoadedAsync();
        Assert.False(vm.ReloadCommand.CanExecute(null));

        Tick(vm, "Site.dwg");

        Assert.True(vm.ReloadCommand.CanExecute(null));
        Assert.True(vm.ReloadFromCommand.CanExecute(null));
        Assert.False(vm.UnloadCommand.CanExecute(null)); // CAD cannot be unloaded.
        Assert.False(vm.UnloadForMeCommand.CanExecute(null));
        Assert.True(vm.PinCommand.CanExecute(null));
        Assert.False(vm.UnpinCommand.CanExecute(null));
    }

    [Fact]
    public async Task Reload_from_needs_exactly_one_tick()
    {
        var (vm, _, _) = await LoadedAsync();

        Tick(vm, "Arch.rvt", "Site.dwg");

        Assert.False(vm.ReloadFromCommand.CanExecute(null));
    }

    [Fact]
    public async Task Pin_changes_the_ticked_links_without_asking()
    {
        var (vm, repo, dialogs) = await LoadedAsync();
        Tick(vm, "Arch.rvt", "Site.dwg");

        await vm.PinCommand.ExecuteAsync(null);

        Assert.Empty(dialogs.Warnings);
        Assert.Equal(LinkAction.Pin, repo.Runs.Single().Action);
        Assert.Equal([1L, 3L], repo.Runs.Single().Ids);
        Assert.Equal("Pinned 2 links", vm.Status.Text);
        Assert.Equal(StatusKind.Success, vm.Status.Kind);
        Assert.All(vm.List.Items.Where(r => r.IsChecked), r => Assert.Equal("All", r.Value.PinnedText));
    }

    [Fact]
    public async Task Ticks_survive_the_refresh_after_an_action()
    {
        var (vm, _, _) = await LoadedAsync();
        Tick(vm, "Arch.rvt");

        await vm.HideCommand.ExecuteAsync(null);

        Assert.Equal(["Arch.rvt"], vm.Ticked.Select(l => l.Name));
        Assert.Equal("Hidden", vm.Ticked.Single().InViewText);
    }

    [Fact]
    public async Task Reloading_revit_links_warns_that_undo_is_cleared()
    {
        var (vm, repo, dialogs) = await LoadedAsync();
        dialogs.ConfirmAnswer = false;
        Tick(vm, "Struct.rvt");

        await vm.ReloadCommand.ExecuteAsync(null);

        Assert.Contains("clears Revit's Undo history", dialogs.Warnings.Single(), StringComparison.Ordinal);
        Assert.Empty(repo.Runs); // The user said no.
    }

    [Fact]
    public async Task Reloading_only_cad_links_does_not_warn()
    {
        var (vm, repo, dialogs) = await LoadedAsync();
        Tick(vm, "Site.dwg");

        await vm.ReloadCommand.ExecuteAsync(null);

        Assert.Empty(dialogs.Warnings);
        Assert.Single(repo.Runs);
    }

    [Fact]
    public async Task Skipped_links_are_named_in_the_status()
    {
        var (vm, _, _) = await LoadedAsync(Link(1, "Arch.rvt"), Link(2, "Site.dwg", LinkKind.Cad));
        Tick(vm, "Arch.rvt", "Site.dwg");

        await vm.UnloadCommand.ExecuteAsync(null);

        Assert.Equal("Unloaded 1 link · skipped 1: Site.dwg (the Revit API cannot unload CAD links)", vm.Status.Text);
        Assert.Equal(StatusKind.Success, vm.Status.Kind);
    }

    [Fact]
    public async Task Reload_from_uses_the_picked_file()
    {
        var (vm, repo, dialogs) = await LoadedAsync();
        dialogs.OpenFileAnswer = @"D:\New\Site v2.dwg";
        Tick(vm, "Site.dwg");

        await vm.ReloadFromCommand.ExecuteAsync(null);

        Assert.Equal((3L, @"D:\New\Site v2.dwg"), repo.ReloadsFrom.Single());
        Assert.Equal("Reloaded 1 link", vm.Status.Text);
    }

    [Fact]
    public async Task Cancelling_the_file_picker_changes_nothing()
    {
        var (vm, repo, _) = await LoadedAsync();
        Tick(vm, "Arch.rvt");

        await vm.ReloadFromCommand.ExecuteAsync(null);

        Assert.Empty(repo.ReloadsFrom);
    }

    [Fact]
    public async Task Category_toggle_without_a_template_flips_it()
    {
        var (vm, repo, dialogs) = await LoadedAsync();
        Assert.Equal("Hide all Revit links", vm.CategoryButtonText);

        await vm.ToggleCategoryCommand.ExecuteAsync(null);

        Assert.Empty(dialogs.Choices);
        Assert.Equal((true, ViewTemplateFix.None), repo.CategoryChanges.Single());
        Assert.Equal("Show all Revit links", vm.CategoryButtonText);
    }

    [Theory]
    [InlineData(0, ViewTemplateFix.ReleaseSetting)]
    [InlineData(1, ViewTemplateFix.RemoveTemplate)]
    public async Task Category_toggle_asks_how_to_get_past_a_locking_template(int choice, ViewTemplateFix expected)
    {
        var repo = new FakeLinkRepository(Link(1, "Arch.rvt")) { Category = new(true, false, "Working Plans") };
        var dialogs = new ScriptedDialogs { ChooseAnswer = choice };
        var vm = new LinkManagerViewModel(repo, dialogs);
        await vm.LoadCommand.ExecuteAsync(null);
        Assert.Contains("locked by template \"Working Plans\"", vm.CategoryText, StringComparison.Ordinal);

        await vm.ToggleCategoryCommand.ExecuteAsync(null);

        Assert.Contains("Working Plans", dialogs.Choices.Single(), StringComparison.Ordinal);
        Assert.Equal((true, expected), repo.CategoryChanges.Single());
    }

    [Fact]
    public async Task Cancelling_the_template_question_changes_nothing()
    {
        var repo = new FakeLinkRepository(Link(1, "Arch.rvt")) { Category = new(true, false, "Working Plans") };
        var vm = new LinkManagerViewModel(repo, new ScriptedDialogs { ChooseAnswer = -1 });
        await vm.LoadCommand.ExecuteAsync(null);

        await vm.ToggleCategoryCommand.ExecuteAsync(null);

        Assert.Empty(repo.CategoryChanges);
    }

    [Fact]
    public async Task Category_toggle_is_off_where_the_view_cannot_hide_links()
    {
        var repo = new FakeLinkRepository(Link(1, "Arch.rvt")) { Category = LinksCategoryState.NotApplicable };
        var vm = new LinkManagerViewModel(repo, new ScriptedDialogs());
        await vm.LoadCommand.ExecuteAsync(null);

        Assert.False(vm.ToggleCategoryCommand.CanExecute(null));
        Assert.Equal("This view cannot show or hide Revit Links.", vm.CategoryText);
    }

    [Fact]
    public async Task A_model_switch_is_reported_and_the_list_reloaded()
    {
        var (vm, repo, _) = await LoadedAsync();
        Tick(vm, "Arch.rvt");
        repo.ActiveModel = new("Tower B", @"C:\Models\Tower B.rvt");

        await vm.PinCommand.ExecuteAsync(null);

        Assert.Equal(StatusKind.Error, vm.Status.Kind);
        Assert.Contains("active model changed", vm.Status.Text, StringComparison.Ordinal);
        Assert.Empty(repo.Runs);
    }
}
