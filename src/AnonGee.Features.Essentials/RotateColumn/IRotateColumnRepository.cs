using AnonGee.Core.Columns;
using AnonGee.Core.Results;
using AnonGee.Core.Text;
using AnonGee.Revit.Documents;

namespace AnonGee.Features.Essentials.RotateColumn;

/// <summary>What Rotate Column read from the model.</summary>
/// <param name="Document">The model, passed back on apply.</param>
/// <param name="Items">Every column: "Family: Type · Mark", detail "Level 1 · A-3".</param>
/// <param name="Columns">Position and rotation of each, by id.</param>
/// <param name="Selected">Ids of the columns selected in Revit when the window read the model.</param>
public sealed record RotateColumnLoad(
    DocumentKey Document,
    IReadOnlyList<NamedItem> Items,
    IReadOnlyDictionary<long, ColumnState> Columns,
    IReadOnlySet<long> Selected);

/// <summary>Model access of Rotate Column; the view model never touches the Revit API.</summary>
public interface IRotateColumnRepository
{
    /// <summary>Every architectural and structural column, with its level and grid mark.</summary>
    Task<RotateColumnLoad> LoadAsync();

    /// <summary>Turns each column about its own vertical axis, in one transaction (one Undo).</summary>
    /// <exception cref="ModelChangedException">The active model is not <paramref name="document"/>.</exception>
    Task<OperationSummary> ApplyAsync(DocumentKey document, IReadOnlyCollection<ColumnTurn> turns);
}
