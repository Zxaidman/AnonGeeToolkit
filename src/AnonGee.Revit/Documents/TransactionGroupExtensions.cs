using Autodesk.Revit.DB;

namespace AnonGee.Revit.Documents;

/// <summary>
/// Several transactions that the user sees as one: one Undo entry, or none at all.
/// </summary>
/// <remarks>
/// Use when a step needs a real regeneration between two changes (each inner
/// <see cref="TransactionExtensions.Change{T}"/> commits and regenerates), but the user
/// should still undo everything with one Ctrl+Z.
/// </remarks>
public static class TransactionGroupExtensions
{
    /// <summary>
    /// Runs <paramref name="work"/> (which opens its own transactions) inside a transaction group
    /// named <paramref name="name"/>, then merges them into one Undo entry. Rolls every inner
    /// transaction back if <paramref name="work"/> throws.
    /// </summary>
    public static T ChangeAsOne<T>(this Document document, string name, Func<T> work) =>
        RunGroup(document, name, work, keep: true);

    /// <summary>
    /// Runs <paramref name="work"/> inside a transaction group and always rolls it back, so the
    /// model ends exactly as it started. For temporary changes made only to read something
    /// (for example unhiding schedule fields to export them).
    /// </summary>
    public static T ChangeTemporarily<T>(this Document document, string name, Func<T> work) =>
        RunGroup(document, name, work, keep: false);

    private static T RunGroup<T>(Document document, string name, Func<T> work, bool keep)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(work);

        using var group = new TransactionGroup(document, name);
        group.Start();
        try
        {
            var result = work();
            if (keep)
            {
                group.Assimilate();
            }
            else
            {
                group.RollBack();
            }

            return result;
        }
        catch
        {
            if (group.GetStatus() == TransactionStatus.Started)
            {
                group.RollBack();
            }

            throw;
        }
    }
}
