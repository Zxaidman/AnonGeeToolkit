using AnonGee.Core.Bridge;

namespace AnonGee.Features.Modeling.Bridge.Commands;

/// <summary>
/// The commands this build has written, by name. <see cref="BridgeRegistry"/> says what may be
/// asked for; this says what can actually run. A declared command with no handler is reported
/// as "declared but not built yet", never as an unknown command.
/// </summary>
/// <remarks>Replaces <c>commands/__init__.py</c> (<c>register_all</c>) and the bound half of <c>bridge/registry.py</c>.</remarks>
public sealed class BridgeCommandSet
{
    private readonly Dictionary<string, IBridgeCommand> _handlers;

    /// <summary>Every command of this build.</summary>
    public BridgeCommandSet()
        : this([
            new EchoCommand(),
            new LevelsSyncCommand(),
            new GridsSyncCommand(),
            new FootingsSyncCommand(),
            new ColumnsSyncCommand(),
            new BeamsSyncCommand(),
            new SlabsSyncCommand(),
            new StairsSyncCommand(),
            new NamingRefreshCommand(),
        ])
    {
    }

    /// <summary>A set of exactly <paramref name="handlers"/> (tests and diagnostics).</summary>
    public BridgeCommandSet(IEnumerable<IBridgeCommand> handlers)
    {
        ArgumentNullException.ThrowIfNull(handlers);
        _handlers = handlers.ToDictionary(h => h.Name, StringComparer.Ordinal);
    }

    /// <summary>The handler for <paramref name="name"/>, or null when this build has none.</summary>
    public IBridgeCommand? Get(string? name) =>
        name is not null && _handlers.TryGetValue(name.Trim(), out var handler) ? handler : null;

    /// <summary>Declared and built, sorted.</summary>
    public IReadOnlyList<string> Ready() =>
        BridgeRegistry.Known().Where(_handlers.ContainsKey).ToList();

    /// <summary>Declared but not built yet, sorted.</summary>
    public IReadOnlyList<string> NotBuilt() =>
        BridgeRegistry.Known().Where(n => !_handlers.ContainsKey(n)).ToList();
}
