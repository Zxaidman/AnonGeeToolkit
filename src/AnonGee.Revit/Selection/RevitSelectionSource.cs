using AnonGee.Core.Elements;
using AnonGee.Revit.Threading;

namespace AnonGee.Revit.Selection;

/// <summary>Revit implementation of <see cref="ISelectionSource"/>: the active view's selection.</summary>
public sealed class RevitSelectionSource(IRevitDispatcher revit) : ISelectionSource
{
    private readonly IRevitDispatcher _revit = revit ?? throw new ArgumentNullException(nameof(revit));

    /// <inheritdoc />
    public Task<IReadOnlySet<long>> ReadAsync() => _revit.RunAsync<IReadOnlySet<long>>(app =>
        app.ActiveUIDocument is { } ui
            ? ui.Selection.GetElementIds().Select(i => i.Value).ToHashSet()
            : new HashSet<long>());
}
