using AnonGee.Core.Text;
using AnonGee.Features.Essentials.BulkTools;
using AnonGee.UI.Status;

namespace AnonGee.Features.Essentials.Tests;

public class BulkRenameViewModelTests
{
    private static async Task<(BulkRenameViewModel Vm, FakeRepository Repo)> LoadedAsync(params string[] names)
    {
        var repo = new FakeRepository(names);
        var vm = new BulkRenameViewModel(BulkTarget.FillPatterns, repo);
        await vm.LoadCommand.ExecuteAsync(null);
        return (vm, repo);
    }

    [Fact]
    public async Task Counts_matches_as_the_user_types()
    {
        var (vm, _) = await LoadedAsync("Solid fill", "Diagonal up", "SOLID dark");

        Assert.Equal("3 fill patterns", vm.CountText);
        vm.FindText = "solid";
        Assert.Equal("2 matches", vm.CountText);
        vm.MatchCase = true;
        Assert.Equal("0 matches", vm.CountText);
    }

    [Fact]
    public async Task Rename_is_disabled_without_find_text()
    {
        var (vm, _) = await LoadedAsync("A");

        Assert.False(vm.RenameCommand.CanExecute(null));
        vm.FindText = "A";
        Assert.True(vm.RenameCommand.CanExecute(null));
    }

    [Fact]
    public async Task Renames_matches_and_reports_collisions_as_skipped()
    {
        var (vm, repo) = await LoadedAsync("OLD-Brick", "OLD-Stone", "NEW-Stone");
        vm.FindText = "OLD-";
        vm.ReplaceText = "NEW-";
        vm.MatchCase = true;

        await vm.RenameCommand.ExecuteAsync(null);

        Assert.Equal([new RenameStep(1, "OLD-Brick", "NEW-Brick")], repo.Renamed);
        Assert.Equal(
            StatusMessage.Success("Renamed 1 fill pattern (1 skipped: empty, duplicate or locked)"),
            vm.Status);
        Assert.Contains("NEW-Brick", vm.Names);
    }

    [Fact]
    public async Task Reports_when_nothing_matches()
    {
        var (vm, repo) = await LoadedAsync("Brick");
        vm.FindText = "zzz";

        await vm.RenameCommand.ExecuteAsync(null);

        Assert.Empty(repo.Renamed);
        Assert.Equal(StatusMessage.Error("No fill pattern names match 'zzz'."), vm.Status);
    }
}
