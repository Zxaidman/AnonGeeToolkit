using System.IO;
using AnonGee.Core.Diagnostics;
using AnonGee.Core.Schedules;
using AnonGee.Core.Text;
using AnonGee.Revit.Documents;
using AnonGee.Revit.Threading;
using Autodesk.Revit.DB;

namespace AnonGee.Features.Essentials.ExportSchedule;

/// <summary>Revit implementation of <see cref="IScheduleRepository"/>.</summary>
/// <remarks>
/// Ported from <c>Action.stack/Export Schedule.pushbutton</c>. Each schedule goes through
/// <see cref="ViewSchedule.Export"/> to a temporary tab-separated file, so the text matches what
/// Revit shows (units, formatting, grouping), then the file is parsed and deleted.
/// </remarks>
public sealed class RevitScheduleRepository : IScheduleRepository
{
    /// <summary>Schedules with this many body rows or fewer are not offered (they hold no data).</summary>
    private const int MinimumBodyRows = 3;

    private readonly IRevitDispatcher _revit;

    /// <summary>Creates the repository.</summary>
    public RevitScheduleRepository(IRevitDispatcher revit) =>
        _revit = revit ?? throw new ArgumentNullException(nameof(revit));

    /// <inheritdoc />
    public Task<ScheduleSnapshot> LoadAsync() =>
        _revit.RunAsync(app =>
        {
            var document = app.RequireActiveDocument();
            var schedules = new FilteredElementCollector(document)
                .OfClass(typeof(ViewSchedule))
                .Cast<ViewSchedule>()
                .Where(IsExportable)
                .Select(s => new NamedItem(s.Id.Value, s.Name))
                .OrderBy(s => s.Name, StringComparer.Ordinal)
                .ToList();
            return new ScheduleSnapshot(DocumentKey.Of(document), document.Title, schedules);
        });

    /// <inheritdoc />
    public Task<IReadOnlyList<ScheduleTable>> ReadAsync(DocumentKey document, IReadOnlyList<long> ids, bool includeHidden)
    {
        ArgumentNullException.ThrowIfNull(ids);
        return _revit.RunAsync<IReadOnlyList<ScheduleTable>>(app =>
        {
            var doc = app.RequireDocument(document);
            var tables = new List<ScheduleTable>();
            foreach (var id in ids)
            {
                if (doc.GetElement(new ElementId(id)) is not ViewSchedule schedule)
                {
                    continue; // Deleted since the list was loaded.
                }

                var rows = includeHidden ? ExportWithHiddenFields(doc, schedule) : Export(schedule);
                tables.Add(new ScheduleTable(schedule.Name, rows));
            }

            return tables;
        });
    }

    private static bool IsExportable(ViewSchedule schedule)
    {
        if (schedule.IsTemplate)
        {
            return false;
        }

        try
        {
            return schedule.GetTableData().GetSectionData(SectionType.Body).NumberOfRows > MinimumBodyRows;
        }
        catch (Autodesk.Revit.Exceptions.ApplicationException ex)
        {
            FileLog.Info($"Export Schedule: {schedule.Name} skipped: {ex.Message}");
            return false;
        }
    }

    /// <summary>
    /// Unhides the hidden fields, exports, and rolls everything back so the model ends exactly as it
    /// was (the pyRevit tool left two Undo entries behind; this leaves none).
    /// </summary>
    private static IReadOnlyList<IReadOnlyList<string>> ExportWithHiddenFields(Document doc, ViewSchedule schedule) =>
        doc.ChangeTemporarily("AnonGee · Export Schedule", () =>
        {
            var unhidden = doc.Change("Unhide schedule fields", () =>
            {
                var definition = schedule.Definition;
                var count = 0;
                for (var i = 0; i < definition.GetFieldCount(); i++)
                {
                    var field = definition.GetField(i);
                    if (field.IsHidden)
                    {
                        field.IsHidden = false;
                        count++;
                    }
                }

                return count;
            });
            FileLog.Info($"Export Schedule: {schedule.Name}: {unhidden} hidden field(s) included");
            return Export(schedule);
        });

    private static IReadOnlyList<IReadOnlyList<string>> Export(ViewSchedule schedule)
    {
        var folder = Path.GetTempPath();
        var name = $"anongee-schedule-{Guid.NewGuid():N}.txt";
        var path = Path.Combine(folder, name);
        var options = new ViewScheduleExportOptions
        {
            FieldDelimiter = "\t",
            TextQualifier = ExportTextQualifier.DoubleQuote,
            ColumnHeaders = ExportColumnHeaders.OneRow,
        };
        schedule.Export(folder, name, options);
        try
        {
            return TsvReader.ParseText(TsvReader.Decode(File.ReadAllBytes(path)));
        }
        finally
        {
            try
            {
                File.Delete(path);
            }
            catch (IOException ex)
            {
                FileLog.Info($"Export Schedule: temporary file not deleted: {ex.Message}");
            }
        }
    }
}
