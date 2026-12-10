using AnonGee.Core.ModelHealth;
using AnonGee.Revit.Documents;

namespace AnonGee.Features.ModelHealth.Health;

/// <summary>A scan of the active model and the model it came from.</summary>
/// <param name="Document">Which model; selection refuses to run against another one.</param>
/// <param name="Scan">What was read.</param>
public sealed record HealthSnapshot(DocumentKey Document, HealthScan Scan);

/// <summary>Model Health's access to Revit. Every call returns plain data and is safe from a modeless window.</summary>
public interface IModelHealthRepository
{
    /// <summary>Reads warnings, families, CAD files and size figures from the active model.</summary>
    /// <exception cref="System.InvalidOperationException">No model is open.</exception>
    Task<HealthSnapshot> ScanAsync(CancellationToken cancellationToken = default);

    /// <summary>Selects <paramref name="ids"/> in <paramref name="document"/> and zooms to them.</summary>
    /// <returns>How many of them still exist and were selected.</returns>
    /// <exception cref="ModelChangedException">The active model is not <paramref name="document"/>.</exception>
    Task<int> SelectAsync(DocumentKey document, IReadOnlyCollection<long> ids);
}
