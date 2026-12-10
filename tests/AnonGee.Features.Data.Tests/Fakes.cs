using AnonGee.Core.ParameterSync;
using AnonGee.Core.Results;
using AnonGee.Core.Text;
using AnonGee.Features.Data.ParameterSync;
using AnonGee.Revit.Documents;
using AnonGee.UI.Dialogs;
using AnonGee.UI.Windows;

namespace AnonGee.Features.Data.Tests;

/// <summary>An in-memory model: two walls with Comments, and a Walls schedule.</summary>
internal sealed class FakeSyncRepository : IParameterSyncRepository
{
    public static readonly DocumentKey Model = new("Tower A", @"C:\Models\Tower A.rvt");

    public static readonly SyncColumn Comments = new("Comments", false, SyncValueKind.Text, false);

    public static readonly SyncColumn Mark = new("Mark", false, SyncValueKind.Text, false);

    public Dictionary<string, string> Values { get; } = new() { ["uid-1"] = "North", ["uid-2"] = "South" };

    public DocumentKey ActiveModel { get; set; } = Model;

    public List<SyncChange> Applied { get; } = [];

    public IReadOnlyList<SyncColumn>? ExportedColumns { get; private set; }

    public Task<SyncSources> LoadSourcesAsync() => Task.FromResult(new SyncSources(ActiveModel, "Tower A",
        [new NamedItem(42, "Wall Schedule")], [new NamedItem(-2000011, "Walls", "2 elements")]));

    public Task<IReadOnlyList<SyncParameterChoice>> LoadParametersAsync(DocumentKey document, SyncSource source)
    {
        Check(document);
        return Task.FromResult<IReadOnlyList<SyncParameterChoice>>([new(Comments, true), new(Mark, false)]);
    }

    public Task<SyncTable> ReadAsync(DocumentKey document, SyncSource source, IReadOnlyList<SyncColumn> columns)
    {
        Check(document);
        ExportedColumns = columns;
        return Task.FromResult(Table(source));
    }

    public Task<SyncTable> ReadCurrentAsync(DocumentKey document, SyncImport import)
    {
        Check(document);
        return Task.FromResult(Table(import.Source ?? new SyncSource(SyncSourceKind.Category, -1, "x")));
    }

    public Task<SyncApplyResult> ApplyAsync(DocumentKey document, IReadOnlyList<SyncChange> changes)
    {
        Check(document);
        Applied.AddRange(changes);
        foreach (var change in changes)
        {
            Values[change.UniqueId] = change.Write!.Text;
        }

        return Task.FromResult(new SyncApplyResult(changes.Count, [], []));
    }

    private SyncTable Table(SyncSource source) => new(source, "Tower A", [Comments],
        Values.Select((v, i) => new SyncRow(v.Key, 101 + i, "Walls", "Basic Wall: Generic 200", 900, [new SyncCell(v.Value, SyncCellState.Editable)])).ToList());

    private void Check(DocumentKey document)
    {
        if (document != ActiveModel)
        {
            throw new ModelChangedException();
        }
    }
}

/// <summary>Keeps "files" in memory as the text grids the real reader returns.</summary>
internal sealed class FakeSyncWorkbook : IParameterSyncWorkbook
{
    public Dictionary<string, Dictionary<string, IReadOnlyList<IReadOnlyList<string>>>> Files { get; } = new(StringComparer.OrdinalIgnoreCase);

    public string? Opened { get; private set; }

    public Task WriteAsync(string path, SyncTable table)
    {
        Files[path] = SyncWorkbookLayout.ToSheets(table, new DateTime(2026, 12, 10, 0, 0, 0, DateTimeKind.Utc)).ToDictionary(
            s => s.Name,
            s => (IReadOnlyList<IReadOnlyList<string>>)new[] { s.Headers.ToList() }.Concat(s.Rows.Select(r => r.Select(SyncValues.Format).ToList())).Select(r => (IReadOnlyList<string>)r).ToList(),
            StringComparer.OrdinalIgnoreCase);
        return Task.CompletedTask;
    }

    public Task<SyncImport> ReadAsync(string path) =>
        Files.TryGetValue(path, out var book) ? Task.FromResult(SyncWorkbookLayout.Parse(book)) : throw new System.IO.FileNotFoundException(path);

    public void Open(string path) => Opened = path;

    /// <summary>Types <paramref name="value"/> into the Comments cell of data row <paramref name="excelRow"/>.</summary>
    public void Edit(string path, int excelRow, string value)
    {
        var book = Files[path];
        var sheet = book.Keys.First(k => !k.StartsWith("AnonGee", StringComparison.Ordinal));
        var rows = book[sheet].ToList();
        var row = rows[excelRow - 1].ToList();
        row[rows[0].ToList().IndexOf("Comments")] = value;
        rows[excelRow - 1] = row;
        book[sheet] = rows;
    }
}

/// <summary>Answers file pickers and confirmations with fixed values.</summary>
internal sealed class FakeDialogs(string? path = null, bool confirm = true) : IDialogService
{
    public int Confirmations { get; private set; }

    public bool Confirm(string title, string message, string confirmText = "OK", MessageKind kind = MessageKind.Info)
    {
        Confirmations++;
        return confirm;
    }

    public string? SaveFile(string title, string filter, string defaultFileName, string? initialDirectory = null) => path;

    public string? OpenFile(string title, string filter, string? initialDirectory = null) => path;

    public bool ConfirmWarning(string title, string message) => throw new NotSupportedException();

    public void Alert(string title, string message, MessageKind kind = MessageKind.Info) => throw new NotSupportedException();

    public int Choose(string title, string message, IReadOnlyList<string> options) => throw new NotSupportedException();

    public IReadOnlyList<T>? Pick<T>(PickListRequest<T> request) => throw new NotSupportedException();

    public void ShowReport(RunReport report) => throw new NotSupportedException();

    public string? PickFolder(string title, string? initialDirectory = null) => throw new NotSupportedException();
}
