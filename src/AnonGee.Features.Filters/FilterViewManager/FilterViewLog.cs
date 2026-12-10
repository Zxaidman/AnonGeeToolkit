using AnonGee.Core.Diagnostics;

namespace AnonGee.Features.Filters.FilterViewManager;

/// <summary>
/// What Filter View Manager and its pane did this session, for the Diagnostics button. Every
/// line also goes to the AnonGee log. Replaces the Python tool's FEAT-tagged tracker.
/// </summary>
public sealed class FilterViewLog
{
    /// <summary>How many lines are kept for the Diagnostics view.</summary>
    public const int Kept = 60;

    private readonly Queue<string> _lines = new();
    private readonly object _gate = new();

    /// <summary>Records one line under <paramref name="tag"/> (UI, PANEL, FEAT-11 ...).</summary>
    public void Record(string tag, string message)
    {
        var line = $"{DateTime.Now:HH:mm:ss} [{tag}] {message}";
        FileLog.Info($"Filter View Manager {line}");
        lock (_gate)
        {
            _lines.Enqueue(line);
            while (_lines.Count > Kept)
            {
                _lines.Dequeue();
            }
        }
    }

    /// <summary>The kept lines, oldest first.</summary>
    public IReadOnlyList<string> Lines()
    {
        lock (_gate)
        {
            return _lines.ToList();
        }
    }
}
