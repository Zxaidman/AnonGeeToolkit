namespace AnonGee.Features.Essentials.JoinPriority;

/// <summary>What Join Priority remembers between runs.</summary>
public sealed class JoinPrioritySettings
{
    /// <summary>Settings key (file name).</summary>
    public const string Key = "JoinPriority";

    /// <summary>The last category order, top first.</summary>
    public List<string> CategoryOrder { get; set; } = [];

    /// <summary>Last state of "Auto-join overlapping elements".</summary>
    public bool AutoJoin { get; set; }

    /// <summary>Last state of "Refresh edge-to-edge joins".</summary>
    public bool RefreshEdges { get; set; }
}
