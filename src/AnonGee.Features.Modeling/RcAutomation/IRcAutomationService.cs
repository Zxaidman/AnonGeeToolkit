using AnonGee.Core.RcAutomation;
using AnonGee.Features.Modeling.Shared.Builders;
using AnonGee.Revit.Documents;

namespace AnonGee.Features.Modeling.RcAutomation;

/// <summary>
/// RC Automation's model access. Every call runs on Revit's thread through the dispatcher;
/// only DTOs come back. The plan itself (element ids, layers) stays on the Revit side, keyed
/// by the document it was made in, so Create builds exactly what was shown and nothing else.
/// </summary>
public interface IRcAutomationService
{
    /// <summary>Reads what the model has that a workbook will want. Writes nothing.</summary>
    Task<RcProbe> ProbeAsync();

    /// <summary>Works out what would be built or reinforced, and keeps the plan for <see cref="CreateAsync"/>. Writes nothing.</summary>
    /// <param name="workbook">The loaded, validated workbook.</param>
    /// <param name="mode">CreateAll or RebarOnly (Reconcile is report-only and refused).</param>
    /// <param name="replace">Rebar mode: replace bars this tool placed before.</param>
    /// <returns>The document the plan belongs to, and the plan.</returns>
    Task<(DocumentKey Document, RcPlan Plan)> PlanAsync(WorkbookData workbook, RcMode mode, bool replace);

    /// <summary>
    /// Builds the kept plan as one undo step ("AnonGee · RC Automation"). Throws
    /// <see cref="ModelChangedException"/> when the active model is not the planned one, and
    /// <see cref="System.InvalidOperationException"/> with a user-facing message when nothing can run.
    /// </summary>
    Task<RcRunResult> CreateAsync(DocumentKey document, bool replace, IdentityParameterMode parameters);

    /// <summary>Drops the kept plan (the window's Clear, or a mode change).</summary>
    void Forget();
}
