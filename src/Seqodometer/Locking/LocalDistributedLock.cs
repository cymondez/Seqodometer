namespace Seqodometer;

/// <summary>純 BCL 單機跨執行緒互斥鎖預設實作（以引用計數管理資源鎖並自動回收閒置項目）。</summary>
public sealed class LocalDistributedLock : IDistributedLock
{
    private readonly Lock _gate = new();
    private readonly Dictionary<string, RefEntry> _entries = new(StringComparer.Ordinal);

    /// <summary>目前尚在持有或等待中的資源鎖項目數。</summary>
    public int ActiveLockCount
    {
        get
        {
            lock (_gate)
            {
                return _entries.Count;
            }
        }
    }

    /// <inheritdoc />
    public async Task<IDistributedLockHandle?> TryAcquireAsync(
        string name,
        TimeSpan timeout = default,
        CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        RefEntry entry;
        lock (_gate)
        {
            if (!_entries.TryGetValue(name, out entry!))
            {
                entry = new RefEntry();
                _entries[name] = entry;
            }

            entry.RefCount++;
        }

        var acquired = false;
        try
        {
            if (timeout < TimeSpan.Zero)
            {
                await entry.Semaphore.WaitAsync(ct).ConfigureAwait(false);
                acquired = true;
            }
            else
            {
                acquired = await entry.Semaphore.WaitAsync(timeout, ct).ConfigureAwait(false);
            }
        }
        catch
        {
            ReleaseEntry(name, entry, releaseSemaphore: false);
            throw;
        }

        if (!acquired)
        {
            ReleaseEntry(name, entry, releaseSemaphore: false);
            return null;
        }

        return new LocalLockHandle(this, name, entry);
    }

    private void ReleaseEntry(string name, RefEntry entry, bool releaseSemaphore)
    {
        var shouldDispose = false;
        lock (_gate)
        {
            if (releaseSemaphore)
            {
                entry.Semaphore.Release();
            }

            entry.RefCount--;
            if (entry.RefCount == 0
                && _entries.TryGetValue(name, out var current)
                && ReferenceEquals(current, entry))
            {
                _entries.Remove(name);
                shouldDispose = true;
            }
        }

        if (shouldDispose)
        {
            entry.Semaphore.Dispose();
        }
    }

    private sealed class RefEntry
    {
        public SemaphoreSlim Semaphore { get; } = new(1, 1);
        public int RefCount { get; set; }
    }

    private sealed class LocalLockHandle(LocalDistributedLock owner, string name, RefEntry entry) : IDistributedLockHandle
    {
        private int _released;

        public ValueTask DisposeAsync()
        {
            if (Interlocked.Exchange(ref _released, 1) == 0)
            {
                owner.ReleaseEntry(name, entry, releaseSemaphore: true);
            }

            return ValueTask.CompletedTask;
        }
    }
}
