using System.Collections.Concurrent;

namespace Seqodometer;

/// <summary>
/// 純 BCL 裝飾器：替任意 <see cref="ISerialDefinitionRepository"/> 加上依時間戳記失效與容量上限控制的記憶體快取，
/// 並於寫入與刪除時精準清除對應範疇項目（零外部快取套件相依）。
/// </summary>
public sealed class CachingSerialDefinitionRepository : ISerialDefinitionRepository
{
    /// <summary>預設最大項目快取筆數上限。</summary>
    public const int DefaultMaxEntries = 1024;

    private readonly ISerialDefinitionRepository _inner;
    private readonly TimeSpan _ttl;
    private readonly TimeProvider _timeProvider;
    private readonly int _maxEntries;
    private readonly ConcurrentDictionary<ItemKey, CacheEntry<SerialDefinition?>> _itemCache = new();
    private readonly ConcurrentDictionary<ScopeKey, CacheEntry<IReadOnlyList<SerialDefinition>>> _listCache = new();
    private long _lastSweepTicks;

    /// <summary>建立發號機定義快取裝飾器。</summary>
    /// <param name="inner">實際負責持久化的內層倉儲。</param>
    /// <param name="ttl">快取存活時間（須大於零）。</param>
    /// <param name="timeProvider">時間提供者；省略時預設 <see cref="TimeProvider.System"/>。</param>
    /// <param name="maxEntries">最大項目快取筆數上限（預設 1024）。</param>
    public CachingSerialDefinitionRepository(
        ISerialDefinitionRepository inner,
        TimeSpan ttl,
        TimeProvider? timeProvider = null,
        int maxEntries = DefaultMaxEntries)
    {
        _inner = inner ?? throw new ArgumentNullException(nameof(inner));
        if (ttl <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(ttl), ttl, "Definition cache TTL must be positive.");
        }

        ArgumentOutOfRangeException.ThrowIfLessThan(maxEntries, 1);

        _ttl = ttl;
        _timeProvider = timeProvider ?? TimeProvider.System;
        _maxEntries = maxEntries;
        _lastSweepTicks = _timeProvider.GetUtcNow().UtcTicks;
    }

    /// <summary>目前快取中的單項定義筆數。</summary>
    public int CachedItemCount => _itemCache.Count;

    /// <inheritdoc />
    public async Task<SerialDefinition?> FindAsync(string name, string? scope = null, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        var key = new ItemKey(scope, name);
        var now = _timeProvider.GetUtcNow();
        if (_itemCache.TryGetValue(key, out var cached) && cached.ExpiresAt > now)
        {
            return cached.Value;
        }

        var loaded = await _inner.FindAsync(name, scope, ct).ConfigureAwait(false);
        var writeNow = _timeProvider.GetUtcNow();
        SweepOrTrimItems(writeNow, insertingNewKey: !_itemCache.ContainsKey(key));
        _itemCache[key] = new CacheEntry<SerialDefinition?>(loaded, writeNow + _ttl);
        return loaded;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<SerialDefinition>> GetListAsync(string? scope = null, CancellationToken ct = default)
    {
        var key = new ScopeKey(scope);
        var now = _timeProvider.GetUtcNow();
        if (_listCache.TryGetValue(key, out var cached) && cached.ExpiresAt > now)
        {
            return cached.Value;
        }

        var loaded = await _inner.GetListAsync(scope, ct).ConfigureAwait(false);
        var writeNow = _timeProvider.GetUtcNow();
        var expiresAt = writeNow + _ttl;

        SweepOrTrimLists(writeNow, insertingNewKey: !_listCache.ContainsKey(key));
        _listCache[key] = new CacheEntry<IReadOnlyList<SerialDefinition>>(loaded, expiresAt);

        foreach (var def in loaded)
        {
            var itemKey = new ItemKey(scope, def.Name);
            SweepOrTrimItems(writeNow, insertingNewKey: !_itemCache.ContainsKey(itemKey));
            _itemCache[itemKey] = new CacheEntry<SerialDefinition?>(def, expiresAt);
        }

        return loaded;
    }

    /// <inheritdoc />
    public async Task SaveAsync(SerialDefinition definition, string? scope = null, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(definition);

        await _inner.SaveAsync(definition, scope, ct).ConfigureAwait(false);
        Invalidate(definition.Name, scope);
    }

    /// <inheritdoc />
    public async Task<bool> DeleteAsync(string name, string? scope = null, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        var deleted = await _inner.DeleteAsync(name, scope, ct).ConfigureAwait(false);
        Invalidate(name, scope);
        return deleted;
    }

    /// <summary>主動使指定範疇層的項目與清單快取失效。</summary>
    /// <param name="name">發號機名稱。</param>
    /// <param name="scope">隔離範疇（全域層為 <c>null</c>）。</param>
    public void Invalidate(string name, string? scope = null)
    {
        _itemCache.TryRemove(new ItemKey(scope, name), out _);
        _listCache.TryRemove(new ScopeKey(scope), out _);
    }

    private void SweepOrTrimItems(DateTimeOffset now, bool insertingNewKey)
    {
        var lastSweep = Interlocked.Read(ref _lastSweepTicks);
        var needPeriodicSweep = now.UtcTicks - lastSweep >= _ttl.Ticks;
        var needCapacityTrim = insertingNewKey && _itemCache.Count >= _maxEntries;

        if (!needPeriodicSweep && !needCapacityTrim)
        {
            return;
        }

        foreach (var pair in _itemCache)
        {
            if (pair.Value.ExpiresAt <= now)
            {
                _itemCache.TryRemove(pair.Key, out _);
            }
        }

        Interlocked.Exchange(ref _lastSweepTicks, now.UtcTicks);

        if (!insertingNewKey || _itemCache.Count < _maxEntries)
        {
            return;
        }

        var removeCount = _itemCache.Count - _maxEntries + 1;
        var victims = _itemCache
            .OrderBy(static p => p.Value.Value is null ? 0 : 1)
            .ThenBy(static p => p.Value.ExpiresAt)
            .Take(removeCount)
            .Select(static p => p.Key)
            .ToArray();

        foreach (var victim in victims)
        {
            _itemCache.TryRemove(victim, out _);
        }
    }

    private void SweepOrTrimLists(DateTimeOffset now, bool insertingNewKey)
    {
        if (!insertingNewKey || _listCache.Count < _maxEntries)
        {
            return;
        }

        foreach (var pair in _listCache)
        {
            if (pair.Value.ExpiresAt <= now)
            {
                _listCache.TryRemove(pair.Key, out _);
            }
        }

        if (_listCache.Count < _maxEntries)
        {
            return;
        }

        var removeCount = _listCache.Count - _maxEntries + 1;
        var victims = _listCache
            .OrderBy(static p => p.Value.ExpiresAt)
            .Take(removeCount)
            .Select(static p => p.Key)
            .ToArray();

        foreach (var victim in victims)
        {
            _listCache.TryRemove(victim, out _);
        }
    }

    private readonly record struct ItemKey(string? Scope, string Name);
    private readonly record struct ScopeKey(string? Scope);
    private readonly record struct CacheEntry<T>(T Value, DateTimeOffset ExpiresAt);
}
