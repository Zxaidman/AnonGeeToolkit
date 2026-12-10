using AnonGee.Core.Elements;
using AnonGee.Core.ModelHealth;
using AnonGee.Core.Reports;
using AnonGee.Core.Results;
using AnonGee.Features.ModelHealth.Health;
using AnonGee.Revit.Documents;
using AnonGee.UI.Dialogs;
using AnonGee.UI.Windows;

namespace AnonGee.Features.ModelHealth.Tests;

/// <summary>An in-memory model with two warnings, one in-place family and two CAD files.</summary>
internal sealed class FakeHealthRepository : IModelHealthRepository
{
    public static readonly DocumentKey Model = new("Tower A", @"C:\Models\Tower A.rvt");

    public DocumentKey ActiveModel { get; set; } = Model;

    public List<long> Existing { get; } = [1, 2, 3, 21, 100, 101];

    public List<IReadOnlyCollection<long>> Selections { get; } = [];

    public Exception? ScanFailure { get; set; }

    public HealthScan Scan { get; set; } = new(
        "Tower A",
        Model.PathName,
        new DateTime(2026, 12, 10, 10, 0, 0),
        [
            new WarningRecord("g1", "Highlighted walls overlap.", "Warning", [1, 2], []),
            new WarningRecord("g2", "Room is not enclosed.", "Warning", [3], []),
        ],
        [new FamilyUsageInfo(20, "Odd roof", "Roofs", true, 1, 1, [21])],
        [
            new CadInstanceInfo(100, 90, "site.dwg", "dwg", false, true, 5, "Level 1", "Level 1", false, ""),
            new CadInstanceInfo(101, 91, "grid.dwg", "dwg", true, false, -1, "", "Level 1", true, ""),
        ],
        [HealthMeasure.Count(HealthKeys.FileSize, 120)]);

    public Task<HealthSnapshot> ScanAsync(CancellationToken cancellationToken = default) =>
        ScanFailure is { } failure ? Task.FromException<HealthSnapshot>(failure) : Task.FromResult(new HealthSnapshot(ActiveModel, Scan));

    public Task<int> SelectAsync(DocumentKey document, IReadOnlyCollection<long> ids)
    {
        if (document != ActiveModel)
        {
            throw new ModelChangedException();
        }

        Selections.Add(ids);
        return Task.FromResult(ids.Count(Existing.Contains));
    }
}

/// <summary>Records what would be written instead of writing it.</summary>
internal sealed class FakeExporter : IReportExporter
{
    public string Filter => "Excel workbook (*.xlsx)|*.xlsx|HTML report (*.html)|*.html";

    public List<(string Path, ReportDocument Report)> Written { get; } = [];

    public List<string> Opened { get; } = [];

    public Exception? Failure { get; set; }

    public Task WriteAsync(string path, ReportDocument report)
    {
        if (Failure is not null)
        {
            return Task.FromException(Failure);
        }

        Written.Add((path, report));
        return Task.CompletedTask;
    }

    public void Open(string path) => Opened.Add(path);
}

/// <summary>Answers the save dialog with a fixed path (null = cancelled); anything else is not expected.</summary>
internal sealed class FakeDialogs(string? savePath) : IDialogService
{
    public string? LastDefaultName { get; private set; }

    public string? SaveFile(string title, string filter, string defaultFileName, string? initialDirectory = null)
    {
        LastDefaultName = defaultFileName;
        return savePath;
    }

    public bool ConfirmWarning(string title, string message) => throw new NotSupportedException();

    public bool Confirm(string title, string message, string confirmText = "OK", MessageKind kind = MessageKind.Info) => throw new NotSupportedException();

    public void Alert(string title, string message, MessageKind kind = MessageKind.Info) => throw new NotSupportedException();

    public int Choose(string title, string message, IReadOnlyList<string> options) => throw new NotSupportedException();

    public IReadOnlyList<T>? Pick<T>(PickListRequest<T> request) => throw new NotSupportedException();

    public void ShowReport(RunReport report) => throw new NotSupportedException();

    public string? OpenFile(string title, string filter, string? initialDirectory = null) => throw new NotSupportedException();

    public string? PickFolder(string title, string? initialDirectory = null) => throw new NotSupportedException();
}
