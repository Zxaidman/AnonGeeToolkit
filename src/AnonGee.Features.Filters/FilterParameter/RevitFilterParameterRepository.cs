using System.Globalization;
using AnonGee.Core.Filters.Parameters;
using AnonGee.Features.Filters.Shared;
using AnonGee.Revit.Documents;
using AnonGee.Revit.Elements;
using AnonGee.Revit.Selection;
using AnonGee.Revit.Threading;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;

namespace AnonGee.Features.Filters.FilterParameter;

/// <summary><see cref="IFilterParameterRepository"/> over the live model, through <see cref="IRevitDispatcher"/>.</summary>
public sealed class RevitFilterParameterRepository : IFilterParameterRepository
{
    // How many elements decide whether a parameter is numeric (the Python tools looked at 20).
    private const int NumericProbe = 20;

    private readonly IRevitDispatcher _revit;

    /// <summary>Creates the repository.</summary>
    public RevitFilterParameterRepository(IRevitDispatcher revit) =>
        _revit = revit ?? throw new ArgumentNullException(nameof(revit));

    /// <inheritdoc/>
    public Task<IReadOnlyList<string>> CategoriesAsync(ElementScope scope) =>
        _revit.RunAsync(app =>
        {
            app.RequireActiveDocument();
            return ScopeQuery.Categories(app.ActiveUIDocument, scope);
        });

    /// <inheritdoc/>
    public Task<ElementSnapshot> LoadAsync(ElementScope scope, IReadOnlyCollection<string> categories) =>
        _revit.RunAsync(app =>
        {
            var doc = app.RequireActiveDocument();
            var elements = ScopeQuery.Elements(app.ActiveUIDocument, categories, scope);
            var listed = elements.Select(e =>
            {
                var type = ElementNames.TypeOf(e);
                return new ElementListing(e.Id.Value, ElementNames.Family(e, type), ElementNames.Type(type));
            }).ToList();
            return new ElementSnapshot(DocumentKey.Of(doc), listed, ParameterReader.Common(elements));
        });

    /// <inheritdoc/>
    public Task<ParameterColumn> ReadColumnAsync(DocumentKey document, IReadOnlyList<long> ids, string parameter)
    {
        ArgumentNullException.ThrowIfNull(ids);
        return _revit.RunAsync(app =>
        {
            var doc = app.RequireDocument(document);
            var samples = new Dictionary<long, ParameterSample?>(ids.Count);
            var values = new SortedSet<string>(StringComparer.Ordinal);
            var toNumber = new Dictionary<string, double>(StringComparer.Ordinal);
            bool? numeric = null;
            var probed = 0;
            foreach (var id in ids)
            {
                var element = doc.GetElement(new ElementId(id));
                var found = element is null ? null : ParameterReader.Lookup(element, parameter);
                if (found is null)
                {
                    samples[id] = null;
                    continue;
                }

                var sample = ParameterReader.Sample(found);
                samples[id] = sample;
                values.Add(sample.Text);
                if (sample.Number is { } number)
                {
                    toNumber[sample.Text] = number;
                }

                // The first element (of the first 20) that has the parameter decides.
                if (numeric is null && probed++ < NumericProbe)
                {
                    numeric = sample.IsNumeric;
                }
            }

            return new ParameterColumn(parameter, numeric ?? false, values.ToList(), toNumber, samples);
        });
    }

    /// <inheritdoc/>
    public Task<IReadOnlyList<string>> CommonParametersAsync(DocumentKey document, IReadOnlyList<long> ids, bool writableOnly)
    {
        ArgumentNullException.ThrowIfNull(ids);
        return _revit.RunAsync(app =>
        {
            var doc = app.RequireDocument(document);
            var elements = ids.Select(id => doc.GetElement(new ElementId(id))).Where(e => e is not null);
            return ParameterReader.Common(elements, writableOnly);
        });
    }

    /// <inheritdoc/>
    public Task<EditOutcome> EditAsync(DocumentKey document, IReadOnlyList<long> ids, IReadOnlyList<ParameterEditRow> edits, string transactionName)
    {
        ArgumentNullException.ThrowIfNull(ids);
        ArgumentNullException.ThrowIfNull(edits);
        return _revit.RunAsync(app =>
        {
            var doc = app.RequireDocument(document);
            return doc.Change(transactionName, () => Edit(doc, ids, edits));
        });
    }

    /// <inheritdoc/>
    public Task<int> SelectAsync(DocumentKey document, IReadOnlyList<long> ids)
    {
        ArgumentNullException.ThrowIfNull(ids);
        return _revit.RunAsync(app =>
        {
            app.RequireDocument(document);
            app.ActiveUIDocument.Select(ids.Select(id => new ElementId(id)));
            return ids.Count;
        });
    }

    private static EditOutcome Edit(Document doc, IReadOnlyList<long> ids, IReadOnlyList<ParameterEditRow> edits)
    {
        var modified = 0;
        var errors = new List<string>();

        // A type parameter is written once per type: twenty doors of one type share it, and
        // prefixing it twenty times would stack the prefix twenty deep.
        var typesDone = new HashSet<(long Type, string Parameter)>();
        foreach (var id in ids)
        {
            var element = doc.GetElement(new ElementId(id));
            if (element is null)
            {
                continue;
            }

            var changed = false;
            foreach (var edit in edits)
            {
                var parameter = element.LookupParameter(edit.Parameter);
                Element target = element;
                if (parameter is null && ElementNames.TypeOf(element) is { } type)
                {
                    parameter = type.LookupParameter(edit.Parameter);
                    target = type;
                }

                if (parameter is null || parameter.IsReadOnly)
                {
                    errors.Add($"Param '{edit.Parameter}' not found/read-only on {id.ToString(CultureInfo.InvariantCulture)}");
                    continue;
                }

                var viaType = !ReferenceEquals(target, element);
                if (viaType && typesDone.Contains((target.Id.Value, edit.Parameter)))
                {
                    changed = true; // Already written through an earlier element of the same type.
                    continue;
                }

                var storage = ParameterReader.StorageOf(parameter);
                var current = storage == ParameterStorage.Text ? parameter.AsString() : null;
                var plan = ParameterEdit.Plan(storage, current, edit.Operation, edit.Value, edit.Replacement);
                if (ParameterWriter.Apply(parameter, plan) is { } error)
                {
                    errors.Add($"Element {id.ToString(CultureInfo.InvariantCulture)}: {error}");
                    continue;
                }

                if (viaType)
                {
                    typesDone.Add((target.Id.Value, edit.Parameter));
                }

                changed = true;
            }

            if (changed)
            {
                modified++;
            }
        }

        return new EditOutcome(modified, errors);
    }
}
