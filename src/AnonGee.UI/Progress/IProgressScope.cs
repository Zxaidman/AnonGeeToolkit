namespace AnonGee.UI.Progress;

/// <summary>What long-running work sees: report progress, check for Cancel.</summary>
public interface IProgressScope
{
    /// <summary>Cancelled when the user presses Cancel. Check it between items.</summary>
    CancellationToken CancellationToken { get; }

    /// <summary>Sets how many steps the work has (0 shows an indeterminate bar).</summary>
    void SetTotal(int total);

    /// <summary>Reports <paramref name="done"/> of the total, with an optional status line.</summary>
    void Report(int done, string? text = null);

    /// <summary>Advances one step.</summary>
    void Advance(string? text = null);
}

/// <summary>A scope that shows nothing; for small runs and for tests.</summary>
public sealed class SilentProgressScope : IProgressScope
{
    /// <summary>The shared instance.</summary>
    public static SilentProgressScope Instance { get; } = new();

    /// <inheritdoc />
    public CancellationToken CancellationToken => CancellationToken.None;

    /// <inheritdoc />
    public void SetTotal(int total)
    {
    }

    /// <inheritdoc />
    public void Report(int done, string? text = null)
    {
    }

    /// <inheritdoc />
    public void Advance(string? text = null)
    {
    }
}
