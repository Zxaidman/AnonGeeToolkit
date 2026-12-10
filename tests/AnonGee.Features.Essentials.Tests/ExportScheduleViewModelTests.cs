using AnonGee.Core.Text;
using AnonGee.Features.Essentials.ExportSchedule;
using AnonGee.Revit.Documents;
using AnonGee.UI.Status;

namespace AnonGee.Features.Essentials.Tests;

public class ExportScheduleViewModelTests
{
    private static readonly DocumentKey Model = new("Tower A", @"C:\Models\Tower A.rvt");

    [Fact]
    public async Task Load_ticks_every_schedule()
    {
        var vm = new ExportScheduleViewModel(new FakeSchedules(), new FakeExporter(), new ReportDialogs());

        await vm.LoadCommand.ExecuteAsync(null);

        Assert.Equal(2, vm.Schedules.CheckedCount);
        Assert.True(vm.ExportCommand.CanExecute(null));
        Assert.Equal(StatusKind.Info, vm.Status.Kind);
    }

    [Fact]
    public async Task Export_writes_the_ticked_schedules_with_the_options_then_opens_and_closes()
    {
        var exporter = new FakeExporter();
        var vm = new ExportScheduleViewModel(new FakeSchedules(), exporter, new ReportDialogs(@"C:\out\a.xlsx"));
        await vm.LoadCommand.ExecuteAsync(null);
        vm.Schedules.Items[0].IsChecked = false;
        vm.ZebraShading = false;
        var closed = false;
        vm.CloseRequested += (_, _) => closed = true;

        await vm.ExportCommand.ExecuteAsync(null);

        Assert.Equal(["Walls"], exporter.Written.Select(t => t.Name));
        Assert.False(exporter.Options!.ZebraShading);
        Assert.Equal(@"C:\out\a.xlsx", exporter.Opened);
        Assert.True(closed);
        Assert.Equal(StatusKind.Success, vm.Status.Kind);
    }

    [Fact]
    public async Task A_skipped_pdf_keeps_the_window_open_with_the_reason()
    {
        var exporter = new FakeExporter { SkipPdf = true };
        var vm = new ExportScheduleViewModel(new FakeSchedules(), exporter, new ReportDialogs(@"C:\out\a.xlsx"));
        await vm.LoadCommand.ExecuteAsync(null);
        var closed = false;
        vm.CloseRequested += (_, _) => closed = true;

        await vm.ExportCommand.ExecuteAsync(null);

        Assert.False(closed);
        Assert.Equal(StatusKind.Error, vm.Status.Kind);
    }

    [Fact]
    public async Task Cancelling_the_save_dialog_does_nothing()
    {
        var exporter = new FakeExporter();
        var vm = new ExportScheduleViewModel(new FakeSchedules(), exporter, new ReportDialogs(savePath: null));
        await vm.LoadCommand.ExecuteAsync(null);

        await vm.ExportCommand.ExecuteAsync(null);

        Assert.Empty(exporter.Written);
    }

    private sealed class FakeSchedules : IScheduleRepository
    {
        public Task<ScheduleSnapshot> LoadAsync() =>
            Task.FromResult(new ScheduleSnapshot(Model, "Tower A", [new NamedItem(1, "Doors"), new NamedItem(2, "Walls")]));

        public Task<IReadOnlyList<ScheduleTable>> ReadAsync(DocumentKey document, IReadOnlyList<long> ids, bool includeHidden) =>
            Task.FromResult<IReadOnlyList<ScheduleTable>>(ids.Select(id => new ScheduleTable(id == 1 ? "Doors" : "Walls", [["T"], ["H"], ["1"]])).ToList());
    }

    private sealed class FakeExporter : IScheduleWorkbookExporter
    {
        public bool SkipPdf { get; init; }

        public List<ScheduleTable> Written { get; } = [];

        public ScheduleExportOptions? Options { get; private set; }

        public string? Opened { get; private set; }

        public Task<ScheduleExportResult> WriteAsync(string path, IReadOnlyList<ScheduleTable> tables, ScheduleExportOptions options)
        {
            Written.AddRange(tables);
            Options = options;
            return Task.FromResult(new ScheduleExportResult("done", SkipPdf));
        }

        public void Open(string path) => Opened = path;
    }
}
