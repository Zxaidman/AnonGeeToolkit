using AnonGee.Core.Bulk;
using AnonGee.Core.Text;
using AnonGee.Features.Essentials.BulkTools;
using AnonGee.UI.Bulk;
using AnonGee.UI.Status;

namespace AnonGee.Features.Essentials.Tests;

public class BulkRenameViewModelTests
{
    private static async Task<(BulkRenameViewModel Vm, FakeRepository Repo)> LoadedAsync(params string[] names)
    {
        var repo = new FakeRepository(names);
        var picker = new BulkKindPicker(new MemorySettings(), BulkPickers.SettingsKey, BulkKinds.With(BulkCapabilities.Rename), BulkPickers.Defaults);
        picker.Select(BulkKinds.FillPatterns);
        var vm = new BulkRenameViewModel(repo, picker);
        await vm.LoadCommand.ExecuteAsync(null);
        return (vm, repo);
    }

    [Fact]
    public async Task Loads_every_name_ticked_and_previews_nothing_without_a_rule()
    {
        var (vm, _) = await LoadedAsync("Solid fill", "Diagonal up");

        Assert.Equal("2 of 2 selected", vm.List.CountText);
        Assert.Empty(vm.Preview);
        Assert.False(vm.RenameCommand.CanExecute(null));
    }

    [Fact]
    public async Task Previews_find_and_replace_as_the_user_types()
    {
        var (vm, _) = await LoadedAsync("Solid fill", "Diagonal up", "SOLID dark");

        vm.FindText = "solid";
        vm.ReplaceText = "Plain";

        Assert.Equal(["Plain dark", "Plain fill"], vm.Preview.Select(r => r.NewName).Order());
        Assert.Equal("2 fill patterns to rename", vm.PreviewText);
        vm.MatchCase = true;
        Assert.Empty(vm.Preview);
    }

    [Fact]
    public async Task Only_ticked_names_are_previewed_and_numbered_in_list_order()
    {
        var (vm, _) = await LoadedAsync("A", "B", "C");
        vm.List.Items.Single(i => i.Label == "B").IsChecked = false;

        vm.Prefix = "P-";
        vm.Renumber = true;

        Assert.Equal(["P-A 01", "P-C 02"], vm.Preview.Select(r => r.NewName));
    }

    [Fact]
    public async Task Renames_what_the_preview_shows_and_reports_duplicates_as_skipped()
    {
        var (vm, repo) = await LoadedAsync("OLD-Brick", "OLD-Stone", "NEW-Stone");
        vm.FindText = "OLD-";
        vm.ReplaceText = "NEW-";
        vm.MatchCase = true;
        Assert.Contains(vm.Preview, r => r.IsConflict && r.NewName == "NEW-Stone");

        await vm.RenameCommand.ExecuteAsync(null);

        Assert.Equal([new RenameStep(1, "OLD-Brick", "NEW-Brick")], repo.Renamed);
        Assert.Equal(StatusMessage.Success("Renamed 1 fill pattern (1 skipped: empty, duplicate or locked)"), vm.Status);
        Assert.Contains(vm.List.Items, i => i.Label == "NEW-Brick");
    }

    [Fact]
    public async Task Changing_the_element_type_reloads_the_list()
    {
        var (vm, repo) = await LoadedAsync("A");

        vm.Picker.Select(BulkKinds.Levels);
        await Task.Yield();

        Assert.Equal(BulkKinds.Levels, repo.LastTarget);
        Assert.Equal("level", vm.Info.Noun);
    }
}
