using AnonGee.Core.Bulk;
using AnonGee.Revit.Bulk;
using AnonGee.Revit.Documents;
using AnonGee.Revit.Threading;

namespace AnonGee.Features.Bulk.Shared;

/// <summary>Revit reads shared by the rule-assign repositories.</summary>
public static class RevitRuleAssign
{
    /// <summary>Rule facts for <paramref name="ids"/>, reading only <paramref name="parameters"/>.</summary>
    public static Task<IReadOnlyList<ElementFacts>> FactsAsync(
        IRevitDispatcher revit, DocumentKey document, IReadOnlyCollection<long> ids, IReadOnlyCollection<string> parameters)
    {
        ArgumentNullException.ThrowIfNull(revit);
        ArgumentNullException.ThrowIfNull(ids);
        ArgumentNullException.ThrowIfNull(parameters);
        var wanted = parameters.ToList();
        return revit.RunAsync<IReadOnlyList<ElementFacts>>(app =>
        {
            var doc = app.RequireDocument(document);
            return BulkReads.Elements(doc, ids).Select(e => ElementFactsReader.Read(e, wanted)).ToList();
        });
    }
}
