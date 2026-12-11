using AnonGee.Core.Results;
using AnonGee.Core.Settings;
using AnonGee.Core.Text;
using AnonGee.Features.Annotation.TagAnnotate;
using AnonGee.Revit.Documents;

namespace AnonGee.Features.Annotation.Tests;

/// <summary>An in-memory active view: records every call, answers with fixed summaries.</summary>
internal sealed class FakeRepository : ITagAnnotateRepository
{
    public static readonly DocumentKey Model = new("Tower A", @"C:\Models\Tower A.rvt");

    public static readonly TagTypeOption DoorTag = new(900, "Door Tag : Standard");
    public static readonly TagTypeOption DoorTagLarge = new(901, "Door Tag : Large");

    public ViewSnapshot Snapshot { get; set; } = new(
        Model, 42, "Level 1", 100, true,
        [
            new CategoryCoverage(-2000023, "Doors", 12, 5, [DoorTag, DoorTagLarge]),
            new CategoryCoverage(-2000011, "Walls", 30, 0, [new TagTypeOption(910, "Wall Tag : Standard")]),
            new CategoryCoverage(-2000080, "Furniture", 8, 8, []),
        ],
        TagsInView: 20, SelectedTags: 3, Grids: 9, Levels: 0, Walls: 30, SelectedElements: 2,
        Views: [new NamedItem(42, "Level 1", "Floor Plan"), new NamedItem(43, "Level 2", "Floor Plan"), new NamedItem(50, "Section 1", "Section")]);

    public int Loads { get; private set; }

    public List<(IReadOnlyList<TagRequest> Requests, TagOptions Options)> Tagged { get; } = [];

    public List<ArrangeOptions> Arranged { get; } = [];

    public List<(IReadOnlyList<long> Views, DimensionOptions Options)> Dimensioned { get; } = [];

    public OperationSummary Result { get; set; } = new(5, 0);

    /// <summary>When set, the next write throws it (then clears).</summary>
    public Exception? FailNext { get; set; }

    public Task<ViewSnapshot> LoadAsync()
    {
        Loads++;
        return Task.FromResult(Snapshot);
    }

    public Task<OperationSummary> TagAsync(ViewSnapshot view, IReadOnlyList<TagRequest> requests, TagOptions options)
    {
        ThrowIfFailing();
        Tagged.Add((requests, options));
        return Task.FromResult(Result);
    }

    public Task<OperationSummary> ArrangeAsync(ViewSnapshot view, ArrangeOptions options)
    {
        ThrowIfFailing();
        Arranged.Add(options);
        return Task.FromResult(Result);
    }

    public Task<OperationSummary> DimensionAsync(ViewSnapshot view, IReadOnlyList<long> viewIds, DimensionOptions options)
    {
        ThrowIfFailing();
        Dimensioned.Add((viewIds, options));
        return Task.FromResult(Result);
    }

    private void ThrowIfFailing()
    {
        if (FailNext is { } failure)
        {
            FailNext = null;
            throw failure;
        }
    }
}

/// <summary>Settings kept in memory.</summary>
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
