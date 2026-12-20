using System.Collections.Concurrent;

namespace Seqodometer;

/// <summary>純記憶體發號機定義倉儲預設實作（供測試與單機原型使用）。</summary>
public sealed class InMemorySerialDefinitionRepository : ISerialDefinitionRepository
{
    private readonly ConcurrentDictionary<StoreKey, SerialDefinition> _store = new();

    /// <inheritdoc />
    public Task<SerialDefinition?> FindAsync(string name, string? scope = null, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ct.ThrowIfCancellationRequested();

        _store.TryGetValue(new StoreKey(scope, name), out var found);
        return Task.FromResult(found);
    }

    /// <inheritdoc />
    public Task<IReadOnlyList<SerialDefinition>> GetListAsync(string? scope = null, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();

        var results = _store
            .Where(pair => string.Equals(pair.Key.Scope, scope, StringComparison.Ordinal))
            .Select(static pair => pair.Value)
            .OrderBy(static d => d.Name, StringComparer.Ordinal)
            .ToArray();

        return Task.FromResult<IReadOnlyList<SerialDefinition>>(results);
    }

    /// <inheritdoc />
    public Task SaveAsync(SerialDefinition definition, string? scope = null, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(definition);
        ArgumentException.ThrowIfNullOrWhiteSpace(definition.Name);
        ct.ThrowIfCancellationRequested();

        _store[new StoreKey(scope, definition.Name)] = definition with
        {
            Segments = [.. definition.Segments],
        };

        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task<bool> DeleteAsync(string name, string? scope = null, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ct.ThrowIfCancellationRequested();

        return Task.FromResult(_store.TryRemove(new StoreKey(scope, name), out _));
    }

    private readonly record struct StoreKey(string? Scope, string Name);
}
