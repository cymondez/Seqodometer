namespace Seqodometer;

/// <summary>
/// 鎖定機制純 POCO 呼叫端選項（核心內建，無外部 IOptions 相依）。
/// 僅包含與後端無關之鎖鍵前綴、取得逾時與叢集安全檢核；鎖租期（TTL）／自動續租與重試間隔由各外部鎖適配器自行管理。
/// </summary>
public sealed class SeqodometerLockingOptions
{
    /// <summary>資源鎖鍵統一前綴，預設為 <c>"seq:"</c>。</summary>
    public string KeyPrefix { get; set; } = "seq:";

    /// <summary>等待取得互斥鎖的逾時時間，預設為 5 秒。</summary>
    public TimeSpan AcquireTimeout { get; set; } = TimeSpan.FromSeconds(5);

    /// <summary>設為 <c>true</c> 時，若實際啟用之 <see cref="IDistributedLock"/> 仍為單機 <see cref="LocalDistributedLock"/>，啟動階段立即快速失敗。</summary>
    public bool RequireDistributedLock { get; set; }

    /// <summary>驗證鎖定選項與啟用中之 <see cref="IDistributedLock"/> 是否符合安全規範。</summary>
    /// <param name="distributedLock">目前啟用之分散式鎖實作。</param>
    public void Validate(IDistributedLock distributedLock)
    {
        ArgumentNullException.ThrowIfNull(distributedLock);

        if (AcquireTimeout < TimeSpan.Zero && AcquireTimeout != Timeout.InfiniteTimeSpan)
        {
            throw new ArgumentOutOfRangeException(
                nameof(AcquireTimeout),
                AcquireTimeout,
                "SeqodometerLockingOptions.AcquireTimeout cannot be negative.");
        }

        if (RequireDistributedLock && distributedLock is LocalDistributedLock)
        {
            throw new InvalidOperationException(
                "SeqodometerLockingOptions.RequireDistributedLock is enabled, but IDistributedLock is still bound to in-process LocalDistributedLock. Register a cross-instance IDistributedLock implementation before running in clustered environments.");
        }
    }
}
