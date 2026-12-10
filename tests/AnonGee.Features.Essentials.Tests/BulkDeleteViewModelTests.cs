using AnonGee.Features.Essentials.BulkTools;
using AnonGee.UI.Status;

namespace AnonGee.Features.Essentials.Tests;

public class BulkDeleteViewModelTests
{
    private static async Task<(BulkDeleteViewModel Vm, FakeRepository Repo, FakeDialogs Dialogs)> LoadedAsync(bool confirm = true)
    {
        var repo = new FakeRepository("AG-Hidden", "AG-Center", "Thin Lines");
        var dialogs = new FakeDialogs(confirm);
        var vm = new BulkDeleteViewModel(BulkTarget.LineStyles, repo, dialogs);
        await vm.LoadCommand.ExecuteAsync(null);
        return (vm, repo, dialogs);
    }

    [Fact]
    public async Task Load_lists_every_item_sorted()
    {
        var (vm, _, _) = await LoadedAsync();

        Assert.Equal(["AG-Center", "AG-Hidden", "Thin Lines"], vm.List.Items.Select(i => i.Label));
        Assert.Equal("0 of 3 selected", vm.List.CountText);
        Assert.Equal(StatusKind.Info, vm.Status.Kind);
    }

    [Fact]
    public async Task Select_all_ticks_only_rows_the_search_shows()
    {
        var (vm, _, _) = await LoadedAsync();

        vm.List.SearchText = "ag-";
        vm.List.SelectAllCommand.Execute(null);

        Assert.Equal(2, vm.List.Items.Count(i => i.IsChecked));
        Assert.Equal("2 of 3 selected", vm.List.CountText);
    }

    [Fact]
    public async Task Delete_is_disabled_until_something_is_ticked()
    {
        var (vm, _, _) = await LoadedAsync();

        Assert.False(vm.DeleteCommand.CanExecute(null));
        vm.List.Items[0].IsChecked = true;
        Assert.True(vm.DeleteCommand.CanExecute(null));
    }

    [Fact]
    public async Task Delete_asks_first_and_does_nothing_on_no()
    {
        var (vm, repo, dialogs) = await LoadedAsync(confirm: false);
        vm.List.Items[0].IsChecked = true;

        await vm.DeleteCommand.ExecuteAsync(null);

        Assert.Equal(1, dialogs.Asked);
        Assert.Empty(repo.Deleted);
    }

    [Fact]
    public async Task Delete_removes_ticked_items_and_reloads()
    {
        var (vm, repo, _) = await LoadedAsync();
        vm.List.Items.Single(i => i.Label == "Thin Lines").IsChecked = true;

        await vm.DeleteCommand.ExecuteAsync(null);

        Assert.Equal([3L], repo.Deleted);
        Assert.Equal(["AG-Center", "AG-Hidden"], vm.List.Items.Select(i => i.Label));
        Assert.Equal(StatusMessage.Success("Deleted 1 line style"), vm.Status);
    }

    [Fact]
    public async Task Delete_refuses_when_the_user_switched_models()
    {
        var (vm, repo, _) = await LoadedAsync();
        vm.List.Items[0].IsChecked = true;
        repo.ActiveModel = new("Tower B", @"C:\Models\Tower B.rvt");

        await vm.DeleteCommand.ExecuteAsync(null);

        Assert.Empty(repo.Deleted);
        Assert.Equal(StatusKind.Error, vm.Status.Kind);
        Assert.Equal("0 of 3 selected", vm.List.CountText); // reloaded from the new model
    }
}
