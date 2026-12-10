using AnonGee.Core.ParameterSync;
using AnonGee.Features.Data.ParameterSync;
using AnonGee.UI.Status;

namespace AnonGee.Features.Data.Tests;

public class ParameterSyncViewModelTests
{
    private const string File = @"C:\out\walls.xlsx";

    private static async Task<(ParameterSyncViewModel Vm, FakeSyncRepository Model, FakeSyncWorkbook Book)> LoadedAsync(bool confirm = true)
    {
        var model = new FakeSyncRepository();
        var book = new FakeSyncWorkbook();
        var vm = new ParameterSyncViewModel(model, book, new FakeDialogs(File, confirm));
        // The fakes complete synchronously, so the parameter list is already filled here. Never
        // add an await that yields: the view's CollectionViews belong to the creating thread.
        await vm.LoadCommand.ExecuteAsync(null);
        return (vm, model, book);
    }

    [Fact]
    public async Task Load_picks_the_first_schedule_and_ticks_its_fields()
    {
        var (vm, _, _) = await LoadedAsync();

        Assert.Equal("Wall Schedule", vm.SelectedSource?.Name);
        Assert.Equal(["I:Comments"], vm.Parameters.CheckedValues);
        Assert.True(vm.ExportCommand.CanExecute(null));
    }

    [Fact]
    public async Task Switching_to_categories_lists_categories()
    {
        var (vm, _, _) = await LoadedAsync();

        vm.SourceKind = SyncSourceKind.Category;

        Assert.Equal("Walls", vm.SelectedSource?.Name);
    }

    [Fact]
    public async Task Export_writes_the_ticked_parameters_opens_the_file_and_remembers_it_for_import()
    {
        var (vm, model, book) = await LoadedAsync();

        await vm.ExportCommand.ExecuteAsync(null);

        Assert.Equal([FakeSyncRepository.Comments], model.ExportedColumns);
        Assert.Equal(File, book.Opened);
        Assert.Equal(File, vm.ImportPath);
        Assert.Equal(StatusKind.Success, vm.Status.Kind);
    }

    [Fact]
    public async Task Import_previews_edits_and_apply_writes_only_the_ticked_ones_then_rechecks()
    {
        var (vm, model, book) = await LoadedAsync();
        await vm.ExportCommand.ExecuteAsync(null);
        book.Edit(File, 2, "North wing");
        book.Edit(File, 3, "South wing");

        await vm.RecheckCommand.ExecuteAsync(null);
        Assert.Equal(2, vm.Preview.Count);
        Assert.All(vm.Preview, r => Assert.True(r.IsChecked));
        vm.Preview[1].IsChecked = false;

        await vm.ApplyCommand.ExecuteAsync(null);

        Assert.Equal(["North wing"], model.Applied.Select(c => c.New));
        Assert.Equal("North wing", model.Values["uid-1"]);
        var left = Assert.Single(vm.Preview); // Compared again: only the unticked edit is still different.
        Assert.Equal("South wing", left.New);
        Assert.Equal(StatusKind.Success, vm.Status.Kind);
    }

    [Fact]
    public async Task Conflicts_start_unticked_and_Tick_conflicts_ticks_them()
    {
        var (vm, model, book) = await LoadedAsync();
        await vm.ExportCommand.ExecuteAsync(null);
        book.Edit(File, 2, "Excel says");
        model.Values["uid-1"] = "Revit says";

        await vm.RecheckCommand.ExecuteAsync(null);
        var conflict = Assert.Single(vm.Preview);
        Assert.Equal(SyncChangeStatus.Conflict, conflict.Change.Status);
        Assert.False(conflict.IsChecked);
        Assert.False(vm.ApplyCommand.CanExecute(null));

        vm.TickConflictsCommand.Execute(null);

        Assert.True(conflict.IsChecked);
        Assert.True(vm.ApplyCommand.CanExecute(null));
    }

    [Fact]
    public async Task Declining_the_confirmation_writes_nothing()
    {
        var (vm, model, book) = await LoadedAsync(confirm: false);
        await vm.ExportCommand.ExecuteAsync(null);
        book.Edit(File, 2, "North wing");
        await vm.RecheckCommand.ExecuteAsync(null);

        await vm.ApplyCommand.ExecuteAsync(null);

        Assert.Empty(model.Applied);
    }

    [Fact]
    public async Task Filter_chips_hide_lines_by_kind()
    {
        var (vm, _, book) = await LoadedAsync();
        await vm.ExportCommand.ExecuteAsync(null);
        book.Edit(File, 2, "North wing");
        await vm.RecheckCommand.ExecuteAsync(null);

        vm.ShowChanges = false;

        Assert.Empty(vm.PreviewView.Cast<object>());
        Assert.Equal("Changes 1", vm.ChangesChip);
    }

    [Fact]
    public async Task A_model_switch_is_reported_and_the_lists_reload()
    {
        var (vm, model, book) = await LoadedAsync();
        await vm.ExportCommand.ExecuteAsync(null);
        book.Edit(File, 2, "North wing");
        await vm.RecheckCommand.ExecuteAsync(null);
        model.ActiveModel = new("Tower B", @"C:\Models\Tower B.rvt");

        await vm.ApplyCommand.ExecuteAsync(null);

        Assert.Equal(StatusKind.Error, vm.Status.Kind);
        Assert.Empty(model.Applied);
        Assert.Empty(vm.Preview);
    }

    [Fact]
    public async Task A_workbook_that_cannot_be_read_is_an_error_line_not_a_crash()
    {
        var model = new FakeSyncRepository();
        var vm = new ParameterSyncViewModel(model, new FakeSyncWorkbook(), new FakeDialogs(@"C:\missing.xlsx"));
        await vm.LoadCommand.ExecuteAsync(null);

        await vm.OpenWorkbookCommand.ExecuteAsync(null);

        Assert.Equal(StatusKind.Error, vm.Status.Kind);
    }
}
