using System.Globalization;
using AnonGee.Core.Diagnostics;
using AnonGee.Core.ParameterSync;
using AnonGee.Core.Text;
using AnonGee.Revit.Documents;
using AnonGee.Revit.Elements;
using AnonGee.Revit.Threading;
using Autodesk.Revit.DB;

namespace AnonGee.Features.Data.ParameterSync;

/// <summary>Revit implementation of <see cref="IParameterSyncRepository"/>. Every call runs on Revit's thread.</summary>
/// <remarks>
/// <para>
/// Elements are read directly (not through <c>ViewSchedule.Export</c>, which Export Schedule
/// uses): an exported schedule is display text without element identity, so it cannot be
/// matched back. A schedule here supplies its elements and its fields as the default columns.
/// </para>
/// <para>
/// Parameters are found by name with <c>LookupParameter</c>, on the element for instance
/// columns and on its type for type columns. When a model has two parameters of the same name
/// (a shared and a project parameter), Revit returns the first; rename one to sync both.
/// </para>
/// </remarks>
public sealed class RevitParameterSyncRepository : IParameterSyncRepository
{
    /// <summary>Elements looked at when listing parameters; enough to meet every parameter a category uses.</summary>
    private const int ParameterSample = 500;

    private const string TransactionName = "AnonGee · Parameter Sync";

    /// <summary>Where a hand-made header's parameter is looked for: on the element first, then on its type.</summary>
    private static readonly bool[] InstanceThenType = [false, true];

    private readonly IRevitDispatcher _revit;

    /// <summary>Creates the repository.</summary>
    public RevitParameterSyncRepository(IRevitDispatcher revit) =>
        _revit = revit ?? throw new ArgumentNullException(nameof(revit));

    /// <inheritdoc />
    public Task<SyncSources> LoadSourcesAsync() =>
        _revit.RunAsync(app =>
        {
            var doc = app.RequireActiveDocument();
            var schedules = new FilteredElementCollector(doc)
                .OfClass(typeof(ViewSchedule))
                .Cast<ViewSchedule>()
                .Where(s => !s.IsTemplate && !s.IsTitleblockRevisionSchedule && !s.IsInternalKeynoteSchedule)
                .Select(s => new NamedItem(s.Id.Value, s.Name, CategoryName(doc, s.Definition.CategoryId)))
                .OrderBy(s => s.Name, NaturalComparer.Instance)
                .ToList();

            var categories = new List<NamedItem>();
            foreach (Category category in doc.Settings.Categories)
            {
                if (category.CategoryType is not (CategoryType.Model or CategoryType.Annotation) || !category.AllowsBoundParameters)
                {
                    continue;
                }

                var count = new FilteredElementCollector(doc).OfCategoryId(category.Id).WhereElementIsNotElementType().GetElementCount();
                if (count > 0)
                {
                    categories.Add(new NamedItem(category.Id.Value, category.Name, Plural.Of(count, "element")));
                }
            }

            categories.Sort((a, b) => NaturalComparer.Instance.Compare(a.Name, b.Name));
            return new SyncSources(DocumentKey.Of(doc), doc.Title, schedules, categories);
        });

    /// <inheritdoc />
    public Task<IReadOnlyList<SyncParameterChoice>> LoadParametersAsync(DocumentKey document, SyncSource source)
    {
        ArgumentNullException.ThrowIfNull(source);
        return _revit.RunAsync<IReadOnlyList<SyncParameterChoice>>(app =>
        {
            var doc = app.RequireDocument(document);
            var elements = Elements(doc, source).Take(ParameterSample).ToList();
            var found = new Dictionary<string, SyncColumn>(StringComparer.Ordinal);
            var userParameters = new HashSet<string>(StringComparer.Ordinal);
            var seenTypes = new HashSet<long>();
            foreach (var element in elements)
            {
                Collect(element, isType: false, found, userParameters);
                if (doc.GetElement(element.GetTypeId()) is ElementType type && seenTypes.Add(type.Id.Value))
                {
                    Collect(type, isType: true, found, userParameters);
                }
            }

            // Suggested columns, in order: the schedule's fields, else the user's own parameters plus Mark and Comments.
            var suggested = source.Kind == SyncSourceKind.Schedule && doc.GetElement(new ElementId(source.Id)) is ViewSchedule schedule
                ? ScheduleFieldKeys(schedule)
                : found.Values.Where(c => !c.IsType && (userParameters.Contains(c.Key) || IsMarkOrComments(c.Name)))
                    .OrderBy(c => c.Name, NaturalComparer.Instance).Select(c => c.Key).ToList();

            var first = suggested.Where(found.ContainsKey).Select(k => new SyncParameterChoice(found[k], Suggested: true));
            var rest = found.Values.Where(c => !suggested.Contains(c.Key))
                .OrderBy(c => c.IsType).ThenBy(c => c.Name, NaturalComparer.Instance)
                .Select(c => new SyncParameterChoice(c, Suggested: false));
            return first.Concat(rest).ToList();

            bool IsMarkOrComments(string name) =>
                name == LabelUtils.GetLabelFor(BuiltInParameter.ALL_MODEL_MARK) || name == LabelUtils.GetLabelFor(BuiltInParameter.ALL_MODEL_INSTANCE_COMMENTS);
        });
    }

    /// <inheritdoc />
    public Task<SyncTable> ReadAsync(DocumentKey document, SyncSource source, IReadOnlyList<SyncColumn> columns)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(columns);
        return _revit.RunAsync(app =>
        {
            var doc = app.RequireDocument(document);
            var specs = columns.Select(c => new ColumnSpec(c.Name, c.IsType, c.UnitTypeId)).ToList();
            return Read(doc, source, Elements(doc, source).ToList(), specs);
        });
    }

    /// <inheritdoc />
    public Task<SyncTable> ReadCurrentAsync(DocumentKey document, SyncImport import)
    {
        ArgumentNullException.ThrowIfNull(import);
        return _revit.RunAsync(app =>
        {
            var doc = app.RequireDocument(document);
            var elements = new List<Element>();
            foreach (var row in import.Rows)
            {
                // UniqueId only, when the sheet has one: element ids are reused across models,
                // so falling back to the id could write to an unrelated element.
                var element = row.UniqueId.Length > 0
                    ? doc.GetElement(row.UniqueId)
                    : row.ElementId is { } id ? doc.GetElement(new ElementId(id)) : null;
                if (element is not null && element is not ElementType)
                {
                    elements.Add(element);
                }
            }

            var specs = import.Columns.Select(c => new ColumnSpec(c.Name, c.IsType, c.UnitTypeId)).ToList();
            var source = import.Source ?? new SyncSource(SyncSourceKind.Category, -1, import.SheetName);
            return Read(doc, source, elements, specs);
        });
    }

    /// <inheritdoc />
    public Task<SyncApplyResult> ApplyAsync(DocumentKey document, IReadOnlyList<SyncChange> changes)
    {
        ArgumentNullException.ThrowIfNull(changes);
        return _revit.RunAsync(app =>
        {
            var doc = app.RequireDocument(document);
            var failures = new List<string>();
            var written = doc.ChangeQuietly(TransactionName, () =>
            {
                var count = 0;
                foreach (var change in changes.Where(c => c.CanApply))
                {
                    var error = Write(doc, change);
                    if (error is null)
                    {
                        count++;
                    }
                    else
                    {
                        failures.Add(string.Create(CultureInfo.InvariantCulture, $"Row {change.SheetRow}, {change.Column?.Name}: {error}"));
                    }
                }

                return count;
            }, out var warnings);
            FileLog.Info($"Parameter Sync: wrote {written} value(s), {failures.Count} refused");
            return new SyncApplyResult(written, failures, warnings);
        });
    }

    private static FilteredElementCollector Elements(Document doc, SyncSource source) => source.Kind switch
    {
        SyncSourceKind.Schedule => new FilteredElementCollector(doc, new ElementId(source.Id)).WhereElementIsNotElementType(),
        _ => new FilteredElementCollector(doc).OfCategoryId(new ElementId(source.Id)).WhereElementIsNotElementType(),
    };

    /// <summary>Reads <paramref name="elements"/>; columns with an unknown scope are resolved (instance first, then type).</summary>
    private static SyncTable Read(Document doc, SyncSource source, IReadOnlyList<Element> elements, IReadOnlyList<ColumnSpec> specs)
    {
        var types = new Dictionary<long, ElementType?>();
        ElementType? TypeOf(Element e)
        {
            var id = e.GetTypeId().Value;
            if (!types.TryGetValue(id, out var type))
            {
                type = id < 0 ? null : doc.GetElement(new ElementId(id)) as ElementType;
                types[id] = type;
            }

            return type;
        }

        // Each column's scope, value type and unit come from the first element that has the parameter.
        var columns = specs.Select(spec =>
        {
            foreach (var isType in spec.IsType is { } fixedScope ? [fixedScope] : InstanceThenType)
            {
                foreach (var element in elements)
                {
                    var owner = isType ? TypeOf(element) : element;
                    if (owner?.LookupParameter(spec.Name) is { StorageType: not StorageType.None } parameter)
                    {
                        return Describe(parameter, isType, spec.UnitTypeId);
                    }
                }
            }

            return new SyncColumn(spec.Name, spec.IsType ?? false, SyncValueKind.Text, IsReadOnly: true);
        }).ToList();

        var rows = elements.Select(element =>
        {
            var type = TypeOf(element);
            var cells = columns.Select(column =>
            {
                var owner = column.IsType ? type : element;
                var parameter = owner?.LookupParameter(column.Name);
                return parameter is null || parameter.StorageType == StorageType.None
                    ? SyncCell.Missing
                    : new SyncCell(Value(parameter, column), parameter.IsReadOnly ? SyncCellState.ReadOnly : SyncCellState.Editable);
            }).ToList();
            var label = type is null ? element.Name : $"{type.FamilyName}: {type.Name}";
            return new SyncRow(element.UniqueId, element.Id.Value, element.Category?.Name ?? string.Empty, label, type?.Id.Value ?? -1, cells);
        }).ToList();

        return new SyncTable(source, doc.Title, columns, rows);
    }

    private static void Collect(Element owner, bool isType, Dictionary<string, SyncColumn> found, HashSet<string> userParameters)
    {
        foreach (Parameter parameter in owner.Parameters)
        {
            if (parameter.StorageType == StorageType.None || parameter.Definition?.Name is not { Length: > 0 } name)
            {
                continue;
            }

            var key = SyncKeys.Column(name, isType);
            if (found.TryAdd(key, Describe(parameter, isType, unitTypeId: null)) && parameter.Id.Value >= 0)
            {
                userParameters.Add(key); // Project and shared parameters have positive ids; built-ins are negative.
            }
        }
    }

    private static SyncColumn Describe(Parameter parameter, bool isType, string? unitTypeId)
    {
        var name = parameter.Definition.Name;
        var kind = KindOf(parameter);
        var unit = kind == SyncValueKind.Number ? ParameterUnits.Resolve(parameter, unitTypeId) : null;
        return new SyncColumn(name, isType, kind, parameter.IsReadOnly, unit?.Symbol ?? string.Empty, unit?.TypeId ?? string.Empty);
    }

    private static SyncValueKind KindOf(Parameter parameter) => parameter.StorageType switch
    {
        StorageType.Double => SyncValueKind.Number,
        StorageType.Integer when parameter.Definition.GetDataType() == SpecTypeId.Boolean.YesNo => SyncValueKind.YesNo,
        StorageType.Integer => SyncValueKind.WholeNumber,
        StorageType.ElementId => SyncValueKind.ElementRef,
        _ => SyncValueKind.Text,
    };

    /// <summary>The value in the column's form; the column's unit for numbers.</summary>
    private static object? Value(Parameter parameter, SyncColumn column)
    {
        if (!parameter.HasValue)
        {
            return null;
        }

        switch (parameter.StorageType)
        {
            case StorageType.String:
                return parameter.AsString() ?? string.Empty;
            case StorageType.Double:
                var unit = column.UnitTypeId.Length > 0 ? new NumberUnit(column.UnitTypeId, column.Unit) : null;
                return ParameterUnits.Read(parameter, unit);
            case StorageType.Integer when column.Kind == SyncValueKind.YesNo:
                return parameter.AsInteger() == 1 ? "Yes" : "No";
            case StorageType.Integer:
                return (long)parameter.AsInteger();
            case StorageType.ElementId:
                var id = parameter.AsElementId();
                if (id == ElementId.InvalidElementId)
                {
                    return string.Empty;
                }

                var name = parameter.Element?.Document.GetElement(id)?.Name ?? parameter.AsValueString() ?? string.Empty;
                return string.Create(CultureInfo.InvariantCulture, $"[{id.Value}] {name}").TrimEnd();
            default:
                return null;
        }
    }

    /// <summary>Writes one change. Null when written, else why not.</summary>
    private static string? Write(Document doc, SyncChange change)
    {
        if (change.Column is not { } column || change.Write is not { } write)
        {
            return "nothing to write";
        }

        var parameter = doc.GetElement(new ElementId(change.TargetId))?.LookupParameter(column.Name);
        if (parameter is null)
        {
            return "the parameter is gone";
        }

        if (parameter.IsReadOnly)
        {
            return "the parameter is read-only";
        }

        var ok = write.Kind switch
        {
            SyncValueKind.Number when write.Number is { } number => ParameterUnits.TryWrite(parameter, number, ParameterUnits.Resolve(parameter, column.UnitTypeId)),
            SyncValueKind.Text => parameter.TrySetFromText(write.Text),
            SyncValueKind.WholeNumber or SyncValueKind.YesNo or SyncValueKind.ElementRef when write.Whole is { } whole =>
                parameter.TrySetFromText(whole.ToString(write.Kind == SyncValueKind.ElementRef ? CultureInfo.InvariantCulture : CultureInfo.CurrentCulture)),
            _ => false,
        };
        return ok ? null : $"Revit refused '{change.New}'";
    }

    private static List<string> ScheduleFieldKeys(ViewSchedule schedule)
    {
        var keys = new List<string>();
        var definition = schedule.Definition;
        for (var i = 0; i < definition.GetFieldCount(); i++)
        {
            var field = definition.GetField(i);
            if (field.ParameterId == ElementId.InvalidElementId || field.FieldType is not (ScheduleFieldType.Instance or ScheduleFieldType.ElementType))
            {
                continue; // Count, formulas, room and host fields belong to other elements.
            }

            keys.Add(SyncKeys.Column(field.GetName(), field.FieldType == ScheduleFieldType.ElementType));
        }

        return keys;
    }

    private static string CategoryName(Document doc, ElementId id) =>
        id == ElementId.InvalidElementId ? "Multi-category" : Category.GetCategory(doc, id)?.Name ?? string.Empty;

    /// <summary>A column to read: name, scope when known, and the unit its numbers should be in.</summary>
    private sealed record ColumnSpec(string Name, bool? IsType, string? UnitTypeId);
}
