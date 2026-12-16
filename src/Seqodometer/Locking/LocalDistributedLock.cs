using System.Collections.Concurrent;

namespace Seqodometer;

/// <summary>純 BCL 單機跨執行緒互斥鎖預設實作（以資源鍵切分獨立的 <see cref="SemaphoreSlim"/>）。</summary>
public sealed class LocalDistributedLock : IDistributedLock
{
    private readonly ConcurrentDictionary<string, SemaphoreSlim> _semaphores = new(StringComparer.Ordinal);

    /// <inheritdoc />
    public async Task<IDistributedLockHandle?> TryAcquireAsync(
        string name,
        TimeSpan timeout = default,
        CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        var semaphore = _semaphores.GetOrAdd(name, static _ => new SemaphoreSlim(1, 1));
        bool acquired;
        if (timeout < TimeSpan.Zero)
        {
            await semaphore.WaitAsync(ct);
            acquired = true;
        }
        else
        {
            acquired = await semaphore.WaitAsync(timeout, ct);
        }

        return acquired ? new LocalLockHandle(semaphore) : null;
    }

    private sealed class LocalLockHandle(SemaphoreSlim semaphore) : IDistributedLockHandle
    {
        private int _released;

        public ValueTask DisposeAsync()
        {
            if (Interlocked.Exchange(ref _released, 1) == 0)
            {
                semaphore.Release();
            }

            return ValueTask.CompletedTask;
        }
    }
}
