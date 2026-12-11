using AnonGee.Core.Geometry2D;
using AnonGee.Core.Geometry3D;
using AnonGee.Core.Results;
using AnonGee.Core.SectionBoxes;
using AnonGee.Core.Settings;
using AnonGee.Features.Views.SectionBox;
using AnonGee.Revit.Documents;
using AnonGee.UI.Dialogs;
using AnonGee.UI.Windows;

namespace AnonGee.Features.Views.Tests;

/// <summary>An in-memory model: a few elements and rooms, and a switchable active view.</summary>
internal sealed class FakeSectionBoxRepository : ISectionBoxRepository
{
    public static readonly DocumentKey Model = new("Tower A", @"C:\Models\Tower A.rvt");

    public DocumentKey ActiveModel { get; set; } = Model;

    public ActiveViewInfo ActiveView { get; set; } = new(7, "Level 1", ActiveViewKind.CalloutHost);

    public List<BoxSource> Elements { get; } = [Square(1, "Walls · Basic Wall", 0), Square(2, "Floors · Slab", 10)];

    public List<BoxSource> Rooms { get; } = [Square(11, "101 Kitchen", 0), Square(12, "102 Bath", 20), new BoxSource(13, "103 Unplaced", [], double.NaN, double.NaN)];

    public List<string> ViewNames { get; } = ["Level 1", "Section - 2 elements"];

    public List<BoxRequest> Requests { get; } = [];

    public List<(BoxSourceKind Kind, bool Pick)> Loads { get; } = [];

    /// <summary>When false, the "selection" is empty unless the call may pick.</summary>
    public bool HasSelection { get; set; } = true;

    public static BoxSource Square(long id, string label, double x) =>
        new(id, label, [new Point2(x, 0), new Point2(x + 4, 0), new Point2(x + 4, 3), new Point2(x, 3)], 0, 9);

    public Task<ActiveViewInfo> ActiveViewAsync() => Task.FromResult(ActiveView);

    /// <summary>Level 1 (the active view, cut at 4 ft), Level 2 (cut at 14 ft) and a section.</summary>
    public List<CalloutHost> Hosts { get; } =
    [
        new(7, "Level 1", "Floor Plan", 4),
        new(8, "Level 2", "Floor Plan", 14),
        new(9, "Section A", "Section", null),
    ];

    public Task<IReadOnlyList<CalloutHost>> HostsAsync() => Task.FromResult<IReadOnlyList<CalloutHost>>(Hosts);

    public Task<BoxSelection?> LoadAsync(BoxSourceKind kind, bool pick)
    {
        Loads.Add((kind, pick));
        if (!HasSelection && !pick)
        {
            return Task.FromResult<BoxSelection?>(null);
        }

        var sources = kind == BoxSourceKind.Rooms ? Rooms : Elements;
        return Task.FromResult<BoxSelection?>(new BoxSelection(ActiveModel, kind, sources, ViewNames, ActiveView));
    }

    public Task<BoxOutcome> CreateAsync(DocumentKey document, BoxRequest request)
    {
        if (document != ActiveModel)
        {
            throw new ModelChangedException();
        }

        Requests.Add(request);
        var names = request.Callouts is { } callouts ? callouts.Select(c => c.Name).ToList() : request.Boxes.Select(b => b.Name).ToList();
        ViewNames.AddRange(names);
        return Task.FromResult(new BoxOutcome(names, [], request.OpenFirst && names.Count > 0 ? names[0] : null));
    }
}

internal sealed class MemorySettings : ISettingsStore
{
    private readonly Dictionary<string, object> _values = [];

    public T Load<T>(string key)
        where T : class, new() =>
        _values.TryGetValue(key, out var value) ? (T)value : new T();

    public void Save<T>(string key, T settings)
        where T : class =>
        _values[key] = settings;
}

/// <summary>Answers confirmations with a fixed choice and counts them; nothing else is expected.</summary>
internal sealed class ConfirmDialogs(bool answer) : IDialogService
{
    public int Asked { get; private set; }

    public bool Confirm(string title, string message, string confirmText = "OK", MessageKind kind = MessageKind.Info)
    {
        Asked++;
        return answer;
    }

    public bool ConfirmWarning(string title, string message) => Confirm(title, message);

    public void ShowReport(RunReport report) => throw new NotSupportedException();

    public string? SaveFile(string title, string filter, string defaultFileName, string? initialDirectory = null) => throw new NotSupportedException();

    public void Alert(string title, string message, MessageKind kind = MessageKind.Info) => throw new NotSupportedException();

    public int Choose(string title, string message, IReadOnlyList<string> options) => throw new NotSupportedException();

    public IReadOnlyList<T>? Pick<T>(PickListRequest<T> request) => throw new NotSupportedException();

    public string? OpenFile(string title, string filter, string? initialDirectory = null) => throw new NotSupportedException();

    public string? PickFolder(string title, string? initialDirectory = null) => throw new NotSupportedException();
}
