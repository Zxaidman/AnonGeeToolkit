using AnonGee.Core.Bulk.Parameters;
using AnonGee.Core.Filters.Parameters;
using AnonGee.Core.Results;
using AnonGee.Core.Text;
using AnonGee.Features.Bulk.Shared;
using AnonGee.Revit.Bulk;
using AnonGee.Revit.Documents;
using AnonGee.Revit.Elements;
// Core.Text also has an ElementNames (name sanitising); this file wants the Revit one.
using ElementNames = AnonGee.Revit.Elements.ElementNames;
using AnonGee.Revit.Threading;
using Autodesk.Revit.DB;

namespace AnonGee.Features.Bulk.ParameterEdit;

/// <summary>Revit implementation of <see cref="IParameterEditRepository"/>.</summary>
/// <remarks>
/// Reads with <see cref="ParameterReader"/> and <see cref="ElementFactsReader"/>, writes with
/// <see cref="ParameterWriter"/>, so units, yes/no words and "[id] name" values behave as in
/// the other Bulk tools.
/// </remarks>
public sealed class RevitParameterEditRepository(IRevitDispatcher revit, IBulkKindRegistry kinds) : IParameterEditRepository
{
    private readonly IRevitDispatcher _revit = revit ?? throw new ArgumentNullException(nameof(revit));
    private readonly IBulkKindRegistry _kinds = kinds ?? throw new ArgumentNullException(nameof(kinds));

    /// <inheritdoc />
    public Task<BulkLoad<NamedItem>> LoadAsync(string kind) => BulkReads.LoadNamedAsync(_revit, _kinds, kind);

    /// <inheritdoc />
    public Task<IReadOnlyList<string>> ParameterNamesAsync(DocumentKey document, IReadOnlyCollection<long> ids)
    {
        ArgumentNullException.ThrowIfNull(ids);
        return _revit.RunAsync(app =>
        {
            var doc = app.RequireDocument(document);
            return ParameterReader.Common(BulkReads.Elements(doc, ids));
        });
    }

    /// <inheritdoc />
    public Task<IReadOnlyList<ParameterTarget>> ReadAsync(DocumentKey document, IReadOnlyCollection<long> ids, string parameter, IReadOnlyCollection<string> fields)
    {
        ArgumentNullException.ThrowIfNull(ids);
        ArgumentNullException.ThrowIfNull(fields);
        ArgumentNullException.ThrowIfNull(parameter); // Empty: facts only, for the list filter.
        var extra = fields.Where(f => !ElementFactsReader.BuiltInFields.Contains(f)).ToList();
        return _revit.RunAsync<IReadOnlyList<ParameterTarget>>(app =>
        {
            var doc = app.RequireDocument(document);
            return BulkReads.Elements(doc, ids).Select(element => Read(element, parameter, extra)).ToList();
        });
    }

    /// <inheritdoc />
    public Task<OperationSummary> ApplyAsync(DocumentKey document, string parameter, IReadOnlyCollection<ParameterStep> steps)
    {
        ArgumentNullException.ThrowIfNull(steps);
        ArgumentException.ThrowIfNullOrWhiteSpace(parameter);
        return _revit.RunAsync(app =>
        {
            var doc = app.RequireDocument(document);
            return BulkBatch.Run(doc, "Bulk Parameter Edit", batch =>
            {
                foreach (var step in steps)
                {
                    var what = $"{parameter} on {step.Id}";
                    if (doc.GetElement(new ElementId(step.Id)) is not { } element
                        || ParameterReader.Lookup(element, parameter) is not { } target)
                    {
                        batch.Skip(what, "element or parameter gone");
                        continue;
                    }

                    batch.Try(what, () =>
                    {
                        // A refusal carries Revit's or the plan's reason into the skip list.
                        var error = ParameterWriter.Apply(target, step.Write);
                        return error is null ? true : throw new InvalidOperationException(error);
                    });
                }
            }).Summary;
        });
    }

    /// <inheritdoc />
    public Task<int> SelectAsync(DocumentKey document, IReadOnlyCollection<long> ids)
    {
        ArgumentNullException.ThrowIfNull(ids);
        return _revit.RunAsync(app =>
        {
            var doc = app.RequireDocument(document);
            var existing = BulkReads.Elements(doc, ids).Select(e => e.Id).ToList();
            app.ActiveUIDocument.Selection.SetElementIds(existing);
            return existing.Count;
        });
    }

    private static ParameterTarget Read(Element element, string parameter, IReadOnlyCollection<string> fields)
    {
        var name = $"{ElementNames.Family(element, ElementNames.TypeOf(element))}: {element.Name}";
        var facts = ElementFactsReader.Read(element, fields);
        if (parameter.Length == 0 || ParameterReader.Lookup(element, parameter) is not { } p)
        {
            return new ParameterTarget(element.Id.Value, name, ParameterStorage.None, string.Empty, string.Empty, true, facts);
        }

        var display = p.DisplayValue();
        var text = p.StorageType == StorageType.String ? p.AsString() ?? string.Empty : display;
        return new ParameterTarget(element.Id.Value, name, ParameterReader.StorageOf(p), display, text, p.IsReadOnly, facts);
    }
}
