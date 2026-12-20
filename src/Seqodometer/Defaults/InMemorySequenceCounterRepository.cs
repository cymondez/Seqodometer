using System.Collections.Concurrent;

namespace Seqodometer;

/// <summary>執行緒安全之純記憶體原子計數器倉儲預設實作（原生支援無鎖 CAS 上限守門）。</summary>
public sealed class InMemorySequenceCounterRepository : ISequenceCounterRepository
{
    private readonly ConcurrentDictionary<SequenceCounterKey, long> _counters = new();

    /// <inheritdoc />
    public bool IsNativelyAtomic => true;

    /// <inheritdoc />
    public Task<long?> TryNextAsync(
        SequenceCounterKey key,
        long? maxValue = null,
        CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();

        if (maxValue is <= 0)
        {
            return Task.FromResult<long?>(null);
        }

        while (true)
        {
            if (_counters.TryGetValue(key, out var current))
            {
                if (maxValue.HasValue && current >= maxValue.Value)
                {
                    return Task.FromResult<long?>(null);
                }

                var next = current + 1;
                if (_counters.TryUpdate(key, next, current))
                {
                    return Task.FromResult<long?>(next);
                }
            }
            else
            {
                if (_counters.TryAdd(key, 1))
                {
                    return Task.FromResult<long?>(1L);
                }
            }
        }
    }
}
