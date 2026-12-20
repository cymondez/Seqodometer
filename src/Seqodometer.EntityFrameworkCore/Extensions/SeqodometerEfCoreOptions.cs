namespace Seqodometer;

/// <summary>選配 <c>Seqodometer.EntityFrameworkCore</c> 橋接套件之資料表與併發設定選項。</summary>
public sealed class SeqodometerEfCoreOptions
{
    /// <summary>是否註冊與映射計數器序列資料表，預設 <c>true</c>。</summary>
    public bool IncludeCounters { get; set; } = true;

    /// <summary>是否註冊與映射發號機定義資料表，預設 <c>true</c>。</summary>
    public bool IncludeDefinitions { get; set; } = true;

    /// <summary>計數器資料表名稱，預設 <c>"seqodometer_counters"</c>。</summary>
    public string CounterTableName { get; set; } = "seqodometer_counters";

    /// <summary>發號機定義資料表名稱，預設 <c>"seqodometer_definitions"</c>。</summary>
    public string DefinitionTableName { get; set; } = "seqodometer_definitions";

    /// <summary>資料表所屬資料庫 Schema（選填）。</summary>
    public string? Schema { get; set; }

    /// <summary>發生樂觀並發或唯一索引建列碰撞時的最大重試次數，預設 32。</summary>
    public int MaxConcurrencyRetries { get; set; } = 32;
}
