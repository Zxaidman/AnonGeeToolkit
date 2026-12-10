using AnonGee.Core.Bulk;

namespace AnonGee.Revit.Bulk;

/// <summary>Every element kind the Bulk tools know, by key.</summary>
public interface IBulkKindRegistry
{
    /// <summary>The kinds that support <paramref name="capability"/>, in drop-down order.</summary>
    IReadOnlyList<BulkKindInfo> Kinds(BulkCapabilities capability);

    /// <summary>The provider of <paramref name="key"/>.</summary>
    /// <exception cref="KeyNotFoundException">No provider is registered for the key.</exception>
    IBulkKindProvider Provider(string key);
}

/// <summary>The registry over the providers given to it (normally <see cref="BuiltInKindProviders.All"/>).</summary>
public sealed class BulkKindRegistry : IBulkKindRegistry
{
    private readonly List<IBulkKindProvider> _ordered;
    private readonly Dictionary<string, IBulkKindProvider> _byKey;

    /// <summary>Creates the registry. Providers keep the order given; a key may appear once.</summary>
    /// <exception cref="System.ArgumentException">Two providers share a key.</exception>
    public BulkKindRegistry(IEnumerable<IBulkKindProvider> providers)
    {
        ArgumentNullException.ThrowIfNull(providers);
        _ordered = providers.ToList();
        _byKey = new Dictionary<string, IBulkKindProvider>(StringComparer.Ordinal);
        foreach (var provider in _ordered)
        {
            if (!_byKey.TryAdd(provider.Info.Key, provider))
            {
                throw new ArgumentException($"Two Bulk providers for \"{provider.Info.Key}\".", nameof(providers));
            }
        }
    }

    /// <inheritdoc />
    public IReadOnlyList<BulkKindInfo> Kinds(BulkCapabilities capability) =>
        _ordered.Select(p => p.Info).Where(i => i.Can(capability)).ToList();

    /// <inheritdoc />
    public IBulkKindProvider Provider(string key) =>
        _byKey.TryGetValue(key, out var provider)
            ? provider
            : throw new KeyNotFoundException($"No Bulk provider for \"{key}\".");
}
