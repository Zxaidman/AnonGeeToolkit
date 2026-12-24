using AnonGee.Core.ModelHealth;
using AnonGee.Features.ModelHealth.Health;
using AnonGee.UI.Status;

namespace AnonGee.Features.ModelHealth.Tests;

public class ModelHealthViewModelTests
{
    private static ModelHealthViewModel Create(FakeHealthRepository? repository = null, FakeExporter? exporter = null, string? savePath = null) =>
        new(repository ?? new FakeHealthRepository(), exporter ?? new FakeExporter(), new FakeDialogs(savePath));

    [Fact]
    public async Task Scan_fills_score_checks_and_tabs()
    {
        var vm = Create();

        await vm.ScanCommand.ExecuteAsync(null);

        Assert.True(vm.HasReport);
        Assert.Equal(vm.Report!.Score.ToString(System.Globalization.CultureInfo.InvariantCulture), vm.ScoreText);
        Assert.Equal(2, vm.WarningGroups.Count);
        Assert.Single(vm.InPlaceFamilies);
        Assert.Equal(2, vm.Cad.Count);
        Assert.Contains(vm.Metrics, m => m.Rule.Key == HealthKeys.FileSize);
        Assert.StartsWith("Warnings · 2", vm.WarningsHeader, StringComparison.Ordinal);
        Assert.Equal(StatusKind.Success, vm.Status.Kind);
        Assert.False(vm.IsBusy);
    }

    [Fact]
    public async Task Scan_failure_shows_in_the_footer()
    {
        var vm = Create(new FakeHealthRepository { ScanFailure = new InvalidOperationException("Open a model first.") });

        await vm.ScanCommand.ExecuteAsync(null);

        Assert.False(vm.HasReport);
        Assert.Equal(StatusMessage.Error("Open a model first."), vm.Status);
        Assert.False(vm.ExportCommand.CanExecute(null));
    }

    [Fact]
    public async Task Select_takes_the_ids_of_any_mix_of_rows()
    {
        var repository = new FakeHealthRepository();
        var vm = Create(repository);
        await vm.ScanCommand.ExecuteAsync(null);

        await vm.SelectCommand.ExecuteAsync(new object[] { vm.WarningGroups[0], vm.Cad[1], vm.InPlaceFamilies[0] });

        Assert.Equal([1L, 2, 21, 101], Assert.Single(repository.Selections));
        Assert.Equal(StatusKind.Success, vm.Status.Kind);
    }

    [Fact]
    public async Task Select_reports_elements_that_no_longer_exist()
    {
        var repository = new FakeHealthRepository();
        repository.Existing.Remove(2);
        var vm = Create(repository);
        await vm.ScanCommand.ExecuteAsync(null);

        await vm.SelectCommand.ExecuteAsync(vm.WarningGroups[0]);

        Assert.Equal(StatusKind.Info, vm.Status.Kind);
        Assert.Contains("1 no longer exist", vm.Status.Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Select_refuses_after_a_model_switch()
    {
        var repository = new FakeHealthRepository();
        var vm = Create(repository);
        await vm.ScanCommand.ExecuteAsync(null);
        repository.ActiveModel = new("Other", @"C:\Other.rvt");

        await vm.SelectCommand.ExecuteAsync(vm.Cad[0]);

        Assert.Equal(StatusKind.Error, vm.Status.Kind);
        Assert.Contains("Read again", vm.Status.Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Select_with_no_elements_says_so()
    {
        var repository = new FakeHealthRepository();
        var vm = Create(repository);
        await vm.ScanCommand.ExecuteAsync(null);

        await vm.SelectCommand.ExecuteAsync(vm.Metrics.First(m => m.Rule.Key == HealthKeys.FileSize));

        Assert.Empty(repository.Selections);
        Assert.Equal(StatusKind.Error, vm.Status.Kind);
    }

    [Fact]
    public async Task Export_writes_the_full_report_and_opens_it()
    {
        var exporter = new FakeExporter();
        var dialogs = @"C:\Reports\Tower A - Model Health.html";
        var vm = Create(exporter: exporter, savePath: dialogs);
        await vm.ScanCommand.ExecuteAsync(null);

        await vm.ExportCommand.ExecuteAsync(null);

        var (path, report) = Assert.Single(exporter.Written);
        Assert.Equal(dialogs, path);
        Assert.Equal(4, report.Tables.Count);
        Assert.StartsWith("AnonGee", report.Generator, StringComparison.Ordinal);
        Assert.Equal([dialogs], exporter.Opened);
        Assert.Equal(StatusKind.Success, vm.Status.Kind);
    }

    [Fact]
    public async Task Export_cancelled_writes_nothing()
    {
        var exporter = new FakeExporter();
        var vm = Create(exporter: exporter, savePath: null);
        await vm.ScanCommand.ExecuteAsync(null);

        await vm.ExportCommand.ExecuteAsync(null);

        Assert.Empty(exporter.Written);
    }

    [Fact]
    public async Task Export_locked_file_is_explained()
    {
        var exporter = new FakeExporter { Failure = new System.IO.IOException("in use") };
        var vm = Create(exporter: exporter, savePath: @"C:\r.xlsx");
        await vm.ScanCommand.ExecuteAsync(null);

        await vm.ExportCommand.ExecuteAsync(null);

        Assert.Equal(StatusKind.Error, vm.Status.Kind);
        Assert.Contains("open in another program", vm.Status.Text, StringComparison.Ordinal);
        Assert.Empty(exporter.Opened);
    }

    [Theory]
    [InlineData("Tower: A/B", "Tower_ A_B")]
    [InlineData("  ...  ", "Model")]
    [InlineData("Plain", "Plain")]
    public void Safe_file_name_replaces_invalid_characters(string name, string expected) =>
        Assert.Equal(expected, ModelHealthViewModel.SafeFileName(name));

    [Theory]
    [InlineData(@"C:\a.xlsx", ReportFormat.Excel)]
    [InlineData(@"C:\a.HTML", ReportFormat.Html)]
    [InlineData(@"C:\a.htm", ReportFormat.Html)]
    [InlineData(@"C:\a.csv", ReportFormat.Unknown)]
    public void Format_follows_the_extension(string path, ReportFormat expected) =>
        Assert.Equal(expected, ReportExporter.FormatOf(path));
}
