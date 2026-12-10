using AnonGee.Core.Diagnostics;
using AnonGee.Core.Results;
using AnonGee.Revit.Documents;
using Autodesk.Revit.DB;

namespace AnonGee.Revit.Bulk;

/// <summary>The outcome of a <see cref="BulkBatch"/> run.</summary>
/// <param name="Summary">Done and skipped counts.</param>
/// <param name="Skipped">One line per skipped item: "Level 3: name already in use".</param>
/// <param name="Warnings">Revit warnings dismissed during the run.</param>
public sealed record BatchResult(OperationSummary Summary, IReadOnlyList<string> Skipped, IReadOnlyList<string> Warnings);

/// <summary>Counts and isolates each item of a batch; given to the work of <see cref="BulkBatch.Run"/>.</summary>
public sealed class BatchScope
{
    private readonly List<string> _skipped = [];
    private readonly string _tool;

    internal BatchScope(Document document, string tool)
    {
        Document = document;
        _tool = tool;
    }

    /// <summary>The model being changed.</summary>
    public Document Document { get; }

    /// <summary>Items changed so far.</summary>
    public int Done { get; private set; }

    /// <summary>Why each skipped item was skipped.</summary>
    public IReadOnlyList<string> Skipped => _skipped;

    /// <summary>
    /// Runs <paramref name="change"/> for one item. Counts it done when it returns true; counts it
    /// skipped, with Revit's reason, when it returns false or Revit refuses (built-in element,
    /// duplicate name, element owned by another user...). The rest of the batch goes on.
    /// </summary>
    /// <param name="what">The item, for the skip list: "Sheet A101".</param>
    /// <param name="change">The change; true when made.</param>
    /// <param name="count">False for a helper step (the first phase of a swap) that should not be counted.</param>
    public bool Try(string what, Func<bool> change, bool count = true)
    {
        ArgumentNullException.ThrowIfNull(change);
        try
        {
            if (change())
            {
                if (count)
                {
                    Done++;
                }

                return true;
            }

            Skip(what, "Revit left it unchanged");
        }
        catch (Exception ex) when (ex is Autodesk.Revit.Exceptions.ApplicationException
                                       or InvalidOperationException
                                       or ArgumentException
                                       or NotSupportedException)
        {
            Skip(what, ex.Message);
        }

        return false;
    }

    /// <summary>Counts <paramref name="what"/> as skipped without trying it.</summary>
    public void Skip(string what, string reason)
    {
        _skipped.Add($"{what}: {reason}");
        FileLog.Info($"{_tool}: skipped {what}: {reason}");
    }
}

/// <summary>
/// Runs a Bulk change as one named transaction, so one Ctrl+Z undoes it, item by item so one
/// refused item never loses the rest. Warnings are dismissed and returned; errors roll back
/// the whole transaction and surface as an exception.
/// </summary>
public static class BulkBatch
{
    /// <summary>The Undo name: "AnonGee · Bulk Renumber".</summary>
    public static string TransactionName(string tool) => $"AnonGee · {tool}";

    /// <summary>Runs <paramref name="work"/> in one transaction named after <paramref name="tool"/>.</summary>
    /// <exception cref="System.InvalidOperationException">Revit did not commit the transaction.</exception>
    public static BatchResult Run(Document document, string tool, Action<BatchScope> work)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentException.ThrowIfNullOrWhiteSpace(tool);
        ArgumentNullException.ThrowIfNull(work);

        var scope = new BatchScope(document, tool);
        document.ChangeQuietly(TransactionName(tool), () =>
        {
            work(scope);
            return true;
        }, out var warnings);
        return new BatchResult(new OperationSummary(scope.Done, scope.Skipped.Count), scope.Skipped, warnings);
    }
}
