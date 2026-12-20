namespace Seqodometer;

/// <summary>跨實例互斥分散式鎖句柄；釋放句柄即釋放該臨界區資源鎖。</summary>
public interface IDistributedLockHandle : IAsyncDisposable
{
}

/// <summary>分散式鎖抽象埠：保護定義寫入與非原生原子計數遞增之跨節點臨界區。</summary>
public interface IDistributedLock
{
    /// <summary>嘗試於指定逾時時間內取得資源鎖；無法取得時回傳 <c>null</c>。</summary>
    /// <param name="name">要鎖定的資源鍵名。</param>
    /// <param name="timeout">等待取得鎖的最長逾時時間。</param>
    /// <param name="ct">取消權杖。</param>
    /// <returns>成功取得時回傳可釋放之鎖句柄；逾時未能取得則回傳 <c>null</c>。</returns>
    Task<IDistributedLockHandle?> TryAcquireAsync(
        string name,
        TimeSpan timeout = default,
        CancellationToken ct = default);
}
