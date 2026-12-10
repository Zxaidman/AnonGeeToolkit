using AnonGee.Core.Bulk;
using AnonGee.Features.Essentials.BulkTools;
using AnonGee.UI.Bulk;
using AnonGee.UI.Status;

namespace AnonGee.Features.Essentials.Tests;

public class BulkDeleteViewModelTests
{
    private static async Task<(BulkDeleteViewModel Vm, FakeRepository Repo, FakeDialogs Dialogs)> LoadedAsync(bool confirm = true)
    {
        var repo = new FakeRepository("AG-Hidden", "AG-Center", "Thin Lines");
        var dialogs = new FakeDialogs(confirm);
        var picker = new BulkKindPicker(new MemorySettings(), BulkPickers.SettingsKey, BulkKinds.With(BulkCapabilities.Delete), BulkPickers.Defaults);
        picker.Select(BulkKinds.LineStyles);
        var vm = new BulkDeleteViewModel(repo, dialogs, picker);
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
    public async Task Worksets_are_not_offered()
    {
        var (vm, _, _) = await LoadedAsync();

        Assert.DoesNotContain(vm.Picker.Options, o => o.Info.Key == BulkKinds.Worksets);
    }

    [Fact]
    public async Task Ticked_items_show_what_depends_on_them()
    {
        var (vm, repo, _) = await LoadedAsync();
        repo.Impacts[1] = new ItemImpact(12, 0, "12 Lines");

        vm.List.Items.Single(i => i.Label == "AG-Hidden").IsChecked = true;
        vm.List.Items.Single(i => i.Label == "Thin Lines").IsChecked = true;
        await vm.UpdateImpactAsync();

        Assert.Equal(["12 Lines", "Not used"], vm.Preview.Select(r => r.Impact));
        Assert.Equal("2 line styles ticked · 1 in use · 12 elements would go with them", vm.PreviewText);
    }

    [Fact]
    public async Task Untick_in_use_keeps_only_unused_items()
    {
        var (vm, repo, _) = await LoadedAsync();
        repo.Impacts[1] = new ItemImpact(3, 0, "3 Lines");
        vm.List.SelectAllCommand.Execute(null);
        await vm.UpdateImpactAsync();

        vm.UntickInUseCommand.Execute(null);

        Assert.Equal([2L, 3L], vm.List.CheckedValues.Order());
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
    public async Task Delete_removes_ticked_items_reloads_and_ranks_the_type_higher()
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
