using AnonGee.Revit.Failures;
using Autodesk.Revit.DB;

namespace AnonGee.Revit.Documents;

/// <summary>One named, undoable transaction per user action.</summary>
public static class TransactionExtensions
{
    /// <summary>
    /// Runs <paramref name="change"/> in a transaction named <paramref name="name"/>
    /// (the text shown in Revit's Undo menu). Rolls back if it throws.
    /// </summary>
    public static T Change<T>(this Document document, string name, Func<T> change) =>
        Run(document, name, change, failures: null);

    /// <summary>Runs <paramref name="change"/> in a named transaction. Rolls back if it throws.</summary>
    public static void Change(this Document document, string name, Action change)
    {
        ArgumentNullException.ThrowIfNull(change);
        Run<object?>(document, name, () =>
        {
            change();
            return null;
        }, failures: null);
    }

    /// <summary>
    /// Like <see cref="Change{T}"/>, but warnings never interrupt the user: they are
    /// collected into <paramref name="warnings"/>, and errors take Revit's default fix.
    /// Use for batch tools that touch many elements (joins, placements).
    /// </summary>
    /// <exception cref="System.InvalidOperationException">Revit rolled the transaction back on an error with no fix.</exception>
    public static T ChangeQuietly<T>(this Document document, string name, Func<T> change, out IReadOnlyList<string> warnings)
    {
        var swallower = new WarningSwallower();
        var result = Run(document, name, change, swallower);
        warnings = swallower.Messages;
        return result;
    }

    private static T Run<T>(Document document, string name, Func<T> change, WarningSwallower? failures)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(change);

        using var transaction = new Transaction(document, name);
        if (failures is not null)
        {
            var options = transaction.GetFailureHandlingOptions();
            options.SetFailuresPreprocessor(failures);
            options.SetClearAfterRollback(true);
            transaction.SetFailureHandlingOptions(options);
        }

        transaction.Start();
        try
        {
            var result = change();
            var status = transaction.Commit();
            if (status != TransactionStatus.Committed)
            {
                var reason = (failures is { Messages.Count: > 0 } ? failures.Messages[^1] : null) ?? status.ToString();
                throw new InvalidOperationException($"Revit did not save \"{name}\": {reason}");
            }

            return result;
        }
        catch
        {
            if (transaction.HasStarted() && !transaction.HasEnded())
            {
                transaction.RollBack();
            }

            throw;
        }
    }
}
