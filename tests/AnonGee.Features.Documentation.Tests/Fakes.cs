using AnonGee.Core.Geometry2D;
using AnonGee.Core.Results;
using AnonGee.Core.Settings;
using AnonGee.Core.Sheets;
using AnonGee.Features.Documentation.SheetManager;
using AnonGee.Revit.Documents;
using AnonGee.UI.Dialogs;
using AnonGee.UI.Windows;

namespace AnonGee.Features.Documentation.Tests;

/// <summary>A small model: two title blocks, three plans, two sheets with viewports.</summary>
internal sealed class FakeSheetRepository : ISheetManagerRepository
{
    public static readonly DocumentKey Model = new("Tower A", @"C:\Models\Tower A.rvt");

    public static readonly TitleBlockType A1 = new(10, "AG Title Block", "A1");
    public static readonly TitleBlockType A3 = new(11, "AG Title Block", "A3");

    public static readonly ViewportInfo GroundPlan = new(500, 1, "Level 0", "FloorPlan", 100, new Rect2(0, 0, 2, 1.5), new Point2(0.5, 0.5));
    public static readonly ViewportInfo GroundKey = new(501, 1, "Key", "Legend", 1, new Rect2(2, 0, 2.2, 0.2), null);
    public static readonly ViewportInfo FirstPlan = new(510, 2, "Level 1", "FloorPlan", 100, new Rect2(0.1, 0, 2.1, 1.5), new Point2(0.6, 0.5));

    public DocumentKey ActiveModel { get; set; } = Model;

    public List<ExistingSheet> Sheets { get; } =
    [
        new(1, "A100", "Ground", 10, [100], new Dictionary<string, string> { ["Drawn By"] = "AK" }),
        new(2, "A101", "First", 10, [101], new Dictionary<string, string>()),
    ];

    public int Loads { get; private set; }

    public IReadOnlyList<SheetPlanItem>? Applied { get; private set; }

    public (long Reference, IReadOnlyList<long> Targets, ViewportAnchor Anchor)? Aligned { get; private set; }

    public Exception? FailNextWrite { get; set; }

    public Task<SheetManagerSnapshot> LoadAsync()
    {
        Loads++;
        var catalog = new SheetCatalog(Sheets, [A1, A3],
        [
            new PlaceableView(100, "Level 0", "Floor Plan", PlaceableKind.View, "A100"),
            new PlaceableView(101, "Level 1", "Floor Plan", PlaceableKind.View, "A101"),
            new PlaceableView(102, "Level 2", "Floor Plan", PlaceableKind.View, null),
        ], ["Drawn By", "Checked By"]);
        IReadOnlyList<SheetViewports> sheets =
        [
            new(1, "A100", "Ground", [GroundKey, GroundPlan]),
            new(2, "A101", "First", [FirstPlan]),
            new(3, "A102", "Empty", []),
        ];
        return Task.FromResult(new SheetManagerSnapshot(ActiveModel, catalog, sheets));
    }

    public Task<SheetApplyResult> ApplyAsync(DocumentKey document, IReadOnlyList<SheetPlanItem> items)
    {
        ThrowIfStale(document);
        Applied = items;
        foreach (var item in items.Where(i => i.Action == SheetAction.Create))
        {
            Sheets.Add(new ExistingSheet(Sheets.Count + 1, item.Number, item.Name, item.TitleBlockId,
                item.ViewsToPlace.Select(v => v.Id).ToList(),
                item.Parameters.ToDictionary(p => p.Name, p => p.NewValue)));
        }

        return Task.FromResult(new SheetApplyResult(items.Count(i => i.Action == SheetAction.Create),
            items.Count(i => i.Action == SheetAction.Update), items.Sum(i => i.ViewsToPlace.Count), [], []));
    }

    public Task<AlignResult> AlignAsync(DocumentKey document, long referenceViewportId, IReadOnlyList<long> targetViewportIds, ViewportAnchor anchor)
    {
        ThrowIfStale(document);
        Aligned = (referenceViewportId, targetViewportIds, anchor);
        return Task.FromResult(new AlignResult(targetViewportIds.Count, 0, 0));
    }

    private void ThrowIfStale(DocumentKey document)
    {
        if (FailNextWrite is { } failure)
        {
            FailNextWrite = null;
            throw failure;
        }

        if (document != ActiveModel)
        {
            throw new ModelChangedException();
        }
    }
}

/// <summary>Workbooks as in-memory grids, by path.</summary>
internal sealed class FakeWorkbook : ISheetListWorkbook
{
    public Dictionary<string, string[][]> Files { get; } = new(StringComparer.OrdinalIgnoreCase);

    public List<(string Path, SheetCatalog Catalog)> Written { get; } = [];

    public IReadOnlyList<string> SheetNames(string path) =>
        Files.ContainsKey(path) ? ["Notes", "Sheets"] : throw new System.IO.FileNotFoundException("Not found", path);

    public SheetList Read(string path, string? worksheet) =>
        SheetListFormat.Read(AnonGee.Core.Tables.HeaderedTable.Parse(Files[path], SheetListFormat.Columns));

    public void Write(string path, SheetCatalog catalog)
    {
        Written.Add((path, catalog));
        var (headers, rows) = SheetListFormat.Export(catalog);
        Files[path] = [[.. headers], .. rows.Select(r => r.ToArray())];
    }
}

/// <summary>Answers file dialogs with fixed paths and records reports.</summary>
internal sealed class FakeDialogs : IDialogService
{
    public string? OpenPath { get; set; }

    public string? SavePath { get; set; }

    public List<RunReport> Reports { get; } = [];

    public void ShowReport(RunReport report) => Reports.Add(report);

    public string? OpenFile(string title, string filter, string? initialDirectory = null) => OpenPath;

    public string? SaveFile(string title, string filter, string defaultFileName, string? initialDirectory = null) => SavePath;

    public void Alert(string title, string message, MessageKind kind = MessageKind.Info) => throw new NotSupportedException();

    public bool Confirm(string title, string message, string confirmText = "OK", MessageKind kind = MessageKind.Info) => throw new NotSupportedException();

    public bool ConfirmWarning(string title, string message) => throw new NotSupportedException();

    public int Choose(string title, string message, IReadOnlyList<string> options) => throw new NotSupportedException();

    public IReadOnlyList<T>? Pick<T>(PickListRequest<T> request) => throw new NotSupportedException();

    public string? PickFolder(string title, string? initialDirectory = null) => throw new NotSupportedException();
}

/// <summary>Settings kept in memory.</summary>
internal sealed class MemorySettings : ISettingsStore
{
    private readonly Dictionary<string, object> _values = [];

    public T Load<T>(string key)
        where T : class, new() => _values.TryGetValue(key, out var value) ? (T)value : new T();

    public void Save<T>(string key, T settings)
        where T : class => _values[key] = settings;
}
