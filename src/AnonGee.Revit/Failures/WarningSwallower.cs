using Autodesk.Revit.DB;

namespace AnonGee.Revit.Failures;

/// <summary>
/// Keeps Revit's warning dialogs out of a batch operation: warnings are deleted (and
/// remembered for the report), errors are resolved with Revit's default resolution
/// where one exists, otherwise the transaction rolls back.
/// </summary>
/// <remarks>
/// The C# counterpart of pyRevit's <c>Transaction(swallow_errors=True)</c>. Attach with
/// <see cref="Documents.TransactionExtensions.ChangeQuietly{T}"/>. A rolled-back transaction
/// shows up as <c>TransactionStatus.RolledBack</c> from Commit, which that helper turns
/// into an exception naming the first error.
/// </remarks>
public sealed class WarningSwallower : IFailuresPreprocessor
{
    private readonly List<string> _messages = [];

    /// <summary>Text of every warning and error seen, in order.</summary>
    public IReadOnlyList<string> Messages => _messages;

    /// <inheritdoc />
    public FailureProcessingResult PreprocessFailures(FailuresAccessor failuresAccessor)
    {
        ArgumentNullException.ThrowIfNull(failuresAccessor);
        var hasUnresolvedError = false;
        foreach (var failure in failuresAccessor.GetFailureMessages())
        {
            _messages.Add(failure.GetDescriptionText());
            if (failure.GetSeverity() == FailureSeverity.Warning)
            {
                failuresAccessor.DeleteWarning(failure);
            }
            else if (failure.HasResolutions())
            {
                failuresAccessor.ResolveFailure(failure);
            }
            else
            {
                hasUnresolvedError = true;
            }
        }

        if (hasUnresolvedError)
        {
            return FailureProcessingResult.ProceedWithRollBack;
        }

        // Resolving a failure can raise new ones; ask Revit to run the check again.
        return failuresAccessor.GetFailureMessages().Count > 0
            ? FailureProcessingResult.ProceedWithCommit
            : FailureProcessingResult.Continue;
    }
}
