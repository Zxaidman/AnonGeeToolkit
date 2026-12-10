using AnonGee.Core.Sheets;
using AnonGee.Features.Documentation.SheetManager;
using AnonGee.UI.Status;

namespace AnonGee.Features.Documentation.Tests;

public class SheetManagerViewModelTests
{
    // A real (empty) file: the view model only reopens a remembered workbook that still exists.
    private static readonly string WorkbookFile = System.IO.Path.GetTempFileName();

    private static readonly string[] Header = ["Sheet Number", "Sheet Name", "Title Block", "Views", "Drawn By"];

    private readonly FakeSheetRepository _repository = new();
    private readonly FakeWorkbook _workbook = new();
    private readonly FakeDialogs _dialogs = new();
    private readonly MemorySettings _settings = new();

    private SheetManagerViewModel Create() =>
        new(_repository, new SheetImportViewModel(_workbook, _dialogs, _settings), _dialogs);

    private async Task<SheetManagerViewModel> LoadedWith(params string[][] rows)
    {
        _workbook.Files[WorkbookFile] = [Header, .. rows];
        _dialogs.OpenPath = WorkbookFile;
        var vm = Create();
        await vm.LoadCommand.ExecuteAsync(null);
        vm.Import.BrowseCommand.Execute(null);
        return vm;
    }

    [Fact]
    public async Task Loading_fills_both_tabs_and_picks_a_default_title_block()
    {
        var vm = Create();
        await vm.LoadCommand.ExecuteAsync(null);

        Assert.Equal(StatusKind.Info, vm.Status.Kind);
        Assert.Contains("2 sheets", vm.Status.Text, StringComparison.Ordinal);
        Assert.Equal(3, vm.Import.TitleBlocks.Count); // "(no title block)" + two types
        Assert.Equal("AG Title Block : A1", vm.Import.DefaultTitleBlock.Name);
        Assert.Equal(2, vm.Align.Sheets.Count); // the empty sheet is not offered
        Assert.False(vm.RunCommand.CanExecute(null));
    }

    [Fact]
    public async Task Opening_a_workbook_previews_each_row_and_apply_sends_only_changes()
    {
        var vm = await LoadedWith(
            ["A100", "Ground", "", "", "AK"],
            ["A101", "First floor", "", "", ""],
            ["A102", "Second", "A3", "Level 2", "MR"],
            ["", "No number", "", "", ""]);

        Assert.Equal("Sheets", vm.Import.SelectedWorksheet);
        Assert.Equal([SheetAction.Unchanged, SheetAction.Update, SheetAction.Create, SheetAction.Error],
            vm.Import.Preview.Select(r => r.Item.Action));
        Assert.Equal((1, 1, 1, 1), (vm.Import.CreateCount, vm.Import.UpdateCount, vm.Import.UnchangedCount, vm.Import.ErrorCount));
        Assert.Equal("Apply", vm.PrimaryText);
        Assert.True(vm.RunCommand.CanExecute(null));

        await vm.RunCommand.ExecuteAsync(null);

        Assert.Equal(["A101", "A102"], _repository.Applied!.Select(i => i.Number));
        Assert.Equal(StatusKind.Success, vm.Status.Kind);
        Assert.Contains("Created 1 sheet", vm.Status.Text, StringComparison.Ordinal);
        Assert.Equal(SheetAction.Unchanged, vm.Import.Preview[2].Item.Action); // re-planned against the reloaded model
    }

    [Fact]
    public async Task Turning_updates_off_skips_existing_sheets()
    {
        var vm = await LoadedWith(["A101", "Renamed", "", "", ""]);
        Assert.Equal(SheetAction.Update, vm.Import.Preview[0].Item.Action);

        vm.Import.UpdateExisting = false;

        Assert.Equal(SheetAction.Skip, vm.Import.Preview[0].Item.Action);
        Assert.False(vm.RunCommand.CanExecute(null));
    }

    [Fact]
    public async Task A_workbook_without_the_required_columns_is_explained()
    {
        _workbook.Files[WorkbookFile] = [["Number only"], ["A1"]];
        _dialogs.OpenPath = WorkbookFile;
        var vm = Create();
        await vm.LoadCommand.ExecuteAsync(null);

        vm.Import.BrowseCommand.Execute(null);

        Assert.Equal(StatusKind.Error, vm.Status.Kind);
        Assert.Contains("Sheet Number", vm.Status.Text, StringComparison.Ordinal);
        Assert.Empty(vm.Import.Preview);
        Assert.False(vm.RunCommand.CanExecute(null));
    }

    [Fact]
    public async Task Export_writes_the_model_and_opens_the_result()
    {
        var vm = Create();
        await vm.LoadCommand.ExecuteAsync(null);
        _dialogs.SavePath = @"C:\Lists\export.xlsx";

        vm.Import.ExportCommand.Execute(null);

        Assert.Single(_workbook.Written);
        Assert.Equal(@"C:\Lists\export.xlsx", vm.Import.WorkbookPath);
        Assert.All(vm.Import.Preview, r => Assert.Equal(SheetAction.Unchanged, r.Item.Action));
    }

    [Fact]
    public async Task The_last_workbook_reopens_next_time()
    {
        await LoadedWith(["A100", "Ground", "", "", ""]);

        var next = Create();
        await next.LoadCommand.ExecuteAsync(null);

        Assert.Equal(WorkbookFile, next.Import.WorkbookPath);
        Assert.Single(next.Import.Preview);
    }

    [Fact]
    public async Task Align_tab_matches_viewports_by_type_and_sends_the_ticked_ones()
    {
        var vm = Create();
        await vm.LoadCommand.ExecuteAsync(null);
        vm.TabIndex = (int)SheetManagerTab.AlignViewports;

        Assert.Equal("Align", vm.PrimaryText);
        Assert.Equal(FakeSheetRepository.GroundPlan, vm.Align.ReferenceViewport); // largest on the first sheet
        var target = Assert.Single(vm.Align.Targets.Items);
        Assert.Equal(FakeSheetRepository.FirstPlan.Id, target.Value);
        Assert.True(vm.RunCommand.CanExecute(null));

        vm.Align.Anchor = ViewportAnchor.Centre;
        await vm.RunCommand.ExecuteAsync(null);

        var (reference, targets, anchor) = _repository.Aligned!.Value;
        Assert.Equal(FakeSheetRepository.GroundPlan.Id, reference);
        Assert.Equal([FakeSheetRepository.FirstPlan.Id], targets);
        Assert.Equal(ViewportAnchor.Centre, anchor);
        Assert.Equal(StatusKind.Success, vm.Status.Kind);
    }

    [Fact]
    public async Task Model_origin_needs_a_reference_that_has_one()
    {
        var vm = Create();
        await vm.LoadCommand.ExecuteAsync(null);
        vm.TabIndex = (int)SheetManagerTab.AlignViewports;

        vm.Align.ReferenceViewport = FakeSheetRepository.GroundKey;

        Assert.Empty(vm.Align.Targets.Items); // no other sheet has a legend
        Assert.False(vm.Align.CanAlign);
    }

    [Fact]
    public async Task A_switched_model_is_refused_and_reloaded()
    {
        var vm = await LoadedWith(["A105", "New", "", "", ""]);
        _repository.ActiveModel = new("Other", @"C:\Other.rvt");
        var loads = _repository.Loads;

        await vm.RunCommand.ExecuteAsync(null);

        Assert.Equal(StatusKind.Error, vm.Status.Kind);
        Assert.Null(_repository.Applied);
        Assert.Equal(loads + 1, _repository.Loads);
    }
}
