namespace Seqodometer;

/// <summary>計數器倉儲埠：僅表達原子遞增與上限守門，不假設任何底層儲存結構。</summary>
public interface ISequenceCounterRepository
{
    /// <summary>
    /// 指示實作端是否在單一儲存命令內即具備跨實例線性化原子檢驗與遞增能力（例如 Redis Lua 或單 SQL RETURNING）。
    /// 回傳 <c>true</c> 時，發號門面可安全略過外部 <see cref="IDistributedLock"/> 鎖定；預設為 <c>false</c>。
    /// </summary>
    bool IsNativelyAtomic => false;

    /// <summary>
    /// 原子遞增並回傳當期下一個序號（從 1 起算）。
    /// 若指定 <paramref name="maxValue"/> 且目前已達或超過該上限，不得遞增、不消耗號碼，並回傳 <c>null</c>。
    /// </summary>
    /// <param name="key">計數序列唯一鍵。</param>
    /// <param name="maxValue">當期允許遞增的最大序號（含）；為 <c>null</c> 表示不限制上限。</param>
    /// <param name="ct">取消權杖。</param>
    /// <returns>成功時回傳遞增後的 1-based 序號；達上限時回傳 <c>null</c>。</returns>
    Task<long?> TryNextAsync(
        SequenceCounterKey key,
        long? maxValue = null,
        CancellationToken ct = default);
}
