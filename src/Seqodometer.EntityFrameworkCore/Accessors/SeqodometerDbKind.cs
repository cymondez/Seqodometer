namespace Seqodometer;

/// <summary>指示 EF Core 存取器目前操作的 Seqodometer 資料表類別，供多庫分離部署路由使用。</summary>
public enum SeqodometerDbKind
{
    /// <summary>計數器序列狀態表（建議跟隨當下業務範疇／租戶資料庫以參與業務交易）。</summary>
    Counter = 0,

    /// <summary>發號機規則定義表（可獨立路由至中央或管理資料庫）。</summary>
    Definition = 1,
}
