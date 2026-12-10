using System.Globalization;
using AnonGee.Core.Filters.Combine;
using AnonGee.Core.Filters.Parameters;
using AnonGee.Features.Filters.Shared;
using AnonGee.Revit.Documents;
using AnonGee.Revit.Elements;
using AnonGee.Revit.Selection;
using AnonGee.Revit.Threading;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;

namespace AnonGee.Features.Filters.ParameterCombine;

/// <summary><see cref="ICombineRepository"/> over the live model, through <see cref="IRevitDispatcher"/>.</summary>
public sealed class RevitCombineRepository : ICombineRepository
{
    /// <summary>The transaction name of Apply.</summary>
    public const string TransactionName = "AnonGee · Parameter Combination";

    private readonly IRevitDispatcher _revit;

    /// <summary>Creates the repository.</summary>
    public RevitCombineRepository(IRevitDispatcher revit) =>
        _revit = revit ?? throw new ArgumentNullException(nameof(revit));

    /// <inheritdoc/>
    public Task<IReadOnlyList<string>> CategoriesAsync(ElementScope scope) =>
        _revit.RunAsync(app =>
        {
            app.RequireActiveDocument();
            return ScopeQuery.Categories(app.ActiveUIDocument, scope, modelOnly: true);
        });

    /// <inheritdoc/>
    public Task<CombineSnapshot> LoadAsync(ElementScope scope, IReadOnlyCollection<string> categories) =>
        _revit.RunAsync(app =>
        {
            var doc = app.RequireActiveDocument();
            return Snapshot(doc, ScopeQuery.Elements(app.ActiveUIDocument, categories, scope));
        });

    /// <inheritdoc/>
    public Task<CombineSnapshot> PickAsync() =>
        _revit.RunAsync(app =>
        {
            var doc = app.RequireActiveDocument();
            try
            {
                var picked = app.ActiveUIDocument.PickElements(_ => true,
                    "Select elements for Parameter Combination, then click Finish (Esc to cancel)");
                return Snapshot(doc, picked);
            }
            catch (Autodesk.Revit.Exceptions.OperationCanceledException)
            {
                return Snapshot(doc, []);
            }
        });

    /// <inheritdoc/>
    public Task<CombineSnapshot> RereadAsync(DocumentKey document, IReadOnlyList<long> ids)
    {
        ArgumentNullException.ThrowIfNull(ids);
        return _revit.RunAsync(app =>
        {
            var doc = app.RequireDocument(document);
            return Snapshot(doc, ids.Select(id => doc.GetElement(new ElementId(id))).Where(e => e is not null).ToList());
        });
    }

    /// <inheritdoc/>
    public Task<CombineOutcome> ApplyAsync(DocumentKey document, string target, IReadOnlyList<(long Id, string Value)> values)
    {
        ArgumentNullException.ThrowIfNull(values);
        return _revit.RunAsync(app =>
        {
            var doc = app.RequireDocument(document);
            return doc.Change(TransactionName, () =>
            {
                var written = 0;
                var failures = new List<string>();
                foreach (var (id, value) in values)
                {
                    var element = doc.GetElement(new ElementId(id));
                    var parameter = element is null ? null : Parameters(doc, element).GetValueOrDefault(target);
                    var idText = id.ToString(CultureInfo.InvariantCulture);
                    if (parameter is null)
                    {
                        failures.Add($"Failed to set ID {idText}: no parameter '{target}'");
                        continue;
                    }

                    try
                    {
                        if (Write(doc, parameter, value))
                        {
                            written++;
                        }
                        else
                        {
                            failures.Add($"Failed to set ID {idText}: Revit would not take '{value}'");
                        }
                    }
                    catch (Exception ex) when (ex is FormatException or OverflowException or Autodesk.Revit.Exceptions.ApplicationException)
                    {
                        failures.Add($"Failed to set ID {idText}: {ex.Message}");
                    }
                }

                return new CombineOutcome(written, failures);
            });
        });
    }

    // A number arrives in the unit the user sees and is stored in Revit's internal one.
    private static bool Write(Document doc, Parameter parameter, string value)
    {
        switch (parameter.StorageType)
        {
            case StorageType.Double:
                var shown = double.Parse(value, NumberStyles.Float, CultureInfo.InvariantCulture);
                var unit = UnitOf(doc, parameter);
                return parameter.Set(unit is null ? shown : UnitUtils.ConvertToInternalUnits(shown, unit));
            case StorageType.Integer:
                return parameter.Set(checked((int)Math.Truncate(double.Parse(value, NumberStyles.Float, CultureInfo.InvariantCulture))));
            default:
                return parameter.Set(value);
        }
    }

    private static CombineSnapshot Snapshot(Document doc, IReadOnlyList<Element> elements)
    {
        var listed = new List<CombineElement>(elements.Count);
        HashSet<string>? targets = null;
        HashSet<string>? sources = null;
        foreach (var element in elements)
        {
            var parameters = Parameters(doc, element);
            var values = parameters.ToDictionary(p => p.Key, p => Read(doc, p.Value), StringComparer.Ordinal);
            var type = ElementNames.TypeOf(element);
            listed.Add(new CombineElement(element.Id.Value, ElementNames.Family(element, type), ElementNames.Type(type), values));

            var writable = parameters.Where(p => !p.Value.IsReadOnly).Select(p => p.Key);
            if (targets is null || sources is null)
            {
                targets = new HashSet<string>(writable, StringComparer.Ordinal);
                sources = new HashSet<string>(parameters.Keys, StringComparer.Ordinal);
            }
            else
            {
                targets.IntersectWith(writable);
                sources.IntersectWith(parameters.Keys);
            }
        }

        return new CombineSnapshot(
            DocumentKey.Of(doc),
            listed,
            (targets ?? []).Order(StringComparer.Ordinal).ToList(),
            (sources ?? []).Order(StringComparer.Ordinal).ToList());
    }

    // Instance parameters by name, type parameters as "[Type] name". A later parameter with the
    // same name replaces an earlier one, as the Python dictionary did.
    private static Dictionary<string, Parameter> Parameters(Document doc, Element element)
    {
        var found = new Dictionary<string, Parameter>(StringComparer.Ordinal);
        foreach (Parameter parameter in element.Parameters)
        {
            if (parameter.Definition?.Name is { Length: > 0 } name)
            {
                found[name] = parameter;
            }
        }

        var typeId = element.GetTypeId();
        if (typeId != ElementId.InvalidElementId && doc.GetElement(typeId) is { } type)
        {
            foreach (Parameter parameter in type.Parameters)
            {
                if (parameter.Definition?.Name is { Length: > 0 } name)
                {
                    found[ParameterCombination.TypePrefix + name] = parameter;
                }
            }
        }

        return found;
    }

    private static CombineValue Read(Document doc, Parameter parameter)
    {
        var storage = ParameterReader.StorageOf(parameter);
        string text, number;
        switch (parameter.StorageType)
        {
            case StorageType.Double:
                var shown = ToDisplay(doc, parameter);
                text = ParameterCombination.FormatG(shown);
                number = ParameterCombination.NumberText(shown);
                break;
            case StorageType.Integer:
                var whole = parameter.AsInteger();
                var asText = whole.ToString(CultureInfo.InvariantCulture);
                text = IsYesNo(parameter) ? (whole == 1 ? "Yes" : "No") : asText;
                number = asText;
                break;
            default:
                text = parameter.AsString() ?? string.Empty;
                number = double.TryParse(string.IsNullOrEmpty(parameter.AsString()) ? "0" : parameter.AsString(),
                    NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed)
                    ? ParameterCombination.NumberText(parsed)
                    : "0.0";
                break;
        }

        return new CombineValue(storage, text, number, parameter.IsReadOnly);
    }

    private static double ToDisplay(Document doc, Parameter parameter)
    {
        var unit = UnitOf(doc, parameter);
        return unit is null ? parameter.AsDouble() : UnitUtils.ConvertFromInternalUnits(parameter.AsDouble(), unit);
    }

    // The project's display unit for a measurable parameter; null for a plain number.
    private static ForgeTypeId? UnitOf(Document doc, Parameter parameter)
    {
        var spec = parameter.Definition?.GetDataType();
        if (spec is null || !UnitUtils.IsMeasurableSpec(spec))
        {
            return null;
        }

        return doc.GetUnits().GetFormatOptions(spec).GetUnitTypeId();
    }

    private static bool IsYesNo(Parameter parameter) =>
        parameter.Definition?.GetDataType() is { } spec && spec == SpecTypeId.Boolean.YesNo;
}
