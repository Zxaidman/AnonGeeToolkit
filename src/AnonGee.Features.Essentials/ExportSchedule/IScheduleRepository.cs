using AnonGee.Core.Text;
using AnonGee.Revit.Documents;

namespace AnonGee.Features.Essentials.ExportSchedule;

/// <summary>The schedules that can be exported, and the model they came from.</summary>
/// <param name="Document">The model.</param>
/// <param name="ModelTitle">The model's title, for the default file name.</param>
/// <param name="Schedules">Exportable schedules, sorted by name.</param>
public sealed record ScheduleSnapshot(DocumentKey Document, string ModelTitle, IReadOnlyList<NamedItem> Schedules);

/// <summary>One schedule as Revit exports it: rows of text, title rows first.</summary>
/// <param name="Name">Schedule name.</param>
/// <param name="Rows">The exported rows.</param>
public sealed record ScheduleTable(string Name, IReadOnlyList<IReadOnlyList<string>> Rows);

/// <summary>Reads schedules for Export Schedule. The view model uses only this interface.</summary>
public interface IScheduleRepository
{
    /// <summary>
    /// Lists the active model's exportable schedules: not templates, and more than 3 body rows.
    /// </summary>
    Task<ScheduleSnapshot> LoadAsync();

    /// <summary>Exports each schedule's rows, in the order given.</summary>
    /// <param name="document">The model the ids belong to.</param>
    /// <param name="ids">Schedule view ids.</param>
    /// <param name="includeHidden">Export hidden fields too. They are unhidden for the export and the model is left unchanged.</param>
    /// <exception cref="ModelChangedException">The active model is not <paramref name="document"/>.</exception>
    Task<IReadOnlyList<ScheduleTable>> ReadAsync(DocumentKey document, IReadOnlyList<long> ids, bool includeHidden);
}
