using Autodesk.Revit.DB;

namespace AnonGee.Revit.Documents;

/// <summary>One named, undoable transaction per user action.</summary>
public static class TransactionExtensions
{
    /// <summary>
    /// Runs <paramref name="change"/> in a transaction named <paramref name="name"/>
    /// (the text shown in Revit's Undo menu). Rolls back if it throws.
    /// </summary>
    public static T Change<T>(this Document document, string name, Func<T> change)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(change);

        using var transaction = new Transaction(document, name);
        transaction.Start();
        try
        {
            var result = change();
            transaction.Commit();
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
