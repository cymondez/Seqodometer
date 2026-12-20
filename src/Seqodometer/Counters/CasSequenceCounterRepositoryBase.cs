namespace Seqodometer;

/// <summary>
/// 提供樂觀並發重試骨架的計數器倉儲輔助基底類別（不強制使用；原生支援單指令原子的倉儲無需繼承）。
/// </summary>
public abstract class CasSequenceCounterRepositoryBase : ISequenceCounterRepository
{
    private readonly int _maxRetries;

    /// <summary>建立 CAS 重試輔助倉儲實例。</summary>
    /// <param name="maxRetries">並發衝突時的最大重試次數（預設 16）。</param>
    protected CasSequenceCounterRepositoryBase(int maxRetries = 16)
    {
        if (maxRetries < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(maxRetries), "Max retries must be at least 1.");
        }

        _maxRetries = maxRetries;
    }

    /// <inheritdoc />
    public virtual bool IsNativelyAtomic => false;

    /// <inheritdoc />
    public async Task<long?> TryNextAsync(
        SequenceCounterKey key,
        long? maxValue = null,
        CancellationToken ct = default)
    {
        if (maxValue is <= 0)
        {
            return null;
        }

        for (var attempt = 0; attempt < _maxRetries; attempt++)
        {
            ct.ThrowIfCancellationRequested();
            var (succeeded, nextValue) = await TryIncrementOnceAsync(key, maxValue, ct).ConfigureAwait(false);
            if (succeeded)
            {
                return nextValue;
            }
        }

        throw new SeqodometerException(
            $"Exceeded {_maxRetries} optimistic concurrency attempts while incrementing counter '{key.Name}' (scope='{key.Scope}', period='{key.Period}').");
    }

    /// <summary>
    /// 執行單次樂觀讀取並嘗試遞增（或在達到 <paramref name="maxValue"/> 時直接回傳已達上限）。
    /// </summary>
    /// <param name="key">計數序列鍵。</param>
    /// <param name="maxValue">允許上限（含）。</param>
    /// <param name="ct">取消權杖。</param>
    /// <returns>
    /// <c>Succeeded = true</c> 與 <c>Value = non-null</c> 表示成功取得新序號；
    /// <c>Succeeded = true</c> 與 <c>Value = null</c> 表示已達容量上限（不再重試）；
    /// <c>Succeeded = false</c> 表示發生並發衝突需重試。
    /// </returns>
    protected abstract Task<(bool Succeeded, long? Value)> TryIncrementOnceAsync(
        SequenceCounterKey key,
        long? maxValue,
        CancellationToken ct);
}
