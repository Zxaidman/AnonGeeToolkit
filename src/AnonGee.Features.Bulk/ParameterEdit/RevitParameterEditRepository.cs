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
/// Reads with <see cref="ParameterReader"/> and writes with <see cref="ParameterWriter"/>, the
/// same code Filter Parameter uses, so units, yes/no words and "[id] name" values behave alike.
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
    public Task<IReadOnlyList<ParameterTarget>> ReadAsync(DocumentKey document, IReadOnlyCollection<long> ids, string parameter, string? source)
    {
        ArgumentNullException.ThrowIfNull(ids);
        ArgumentException.ThrowIfNullOrWhiteSpace(parameter);
        return _revit.RunAsync<IReadOnlyList<ParameterTarget>>(app =>
        {
            var doc = app.RequireDocument(document);
            return BulkReads.Elements(doc, ids).Select(element => Read(element, parameter, source)).ToList();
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

    private static ParameterTarget Read(Element element, string parameter, string? source)
    {
        var name = $"{ElementNames.Family(element, ElementNames.TypeOf(element))}: {element.Name}";
        string? sourceValue = null;
        if (!string.IsNullOrWhiteSpace(source) && ParameterReader.Lookup(element, source) is { } from)
        {
            sourceValue = from.StorageType == StorageType.String ? from.AsString() ?? string.Empty : from.DisplayValue();
        }

        if (ParameterReader.Lookup(element, parameter) is not { } p)
        {
            return new ParameterTarget(element.Id.Value, name, ParameterStorage.None, string.Empty, string.Empty, true, sourceValue);
        }

        var display = p.DisplayValue();
        var text = p.StorageType == StorageType.String ? p.AsString() ?? string.Empty : display;
        return new ParameterTarget(element.Id.Value, name, ParameterReader.StorageOf(p), display, text, p.IsReadOnly, sourceValue);
    }
}
