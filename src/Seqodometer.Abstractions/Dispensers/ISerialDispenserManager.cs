namespace Seqodometer;

/// <summary>發號機後台管理與預覽驗證門面。</summary>
public interface ISerialDispenserManager
{
    /// <summary>取得計數盤選項、已註冊欄位值來源及支援重設期間的型錄資訊。</summary>
    /// <param name="ct">取消權杖。</param>
    /// <returns>發號機建構元件型錄。</returns>
    Task<SerialCatalog> GetCatalogAsync(CancellationToken ct = default);

    /// <summary>查詢指定值來源的可選成員／候選清單。</summary>
    /// <param name="source">值來源名稱。</param>
    /// <param name="query">分頁與關鍵字查詢參數。</param>
    /// <param name="ct">取消權杖。</param>
    /// <returns>分頁候選值清單。</returns>
    Task<SerialValueListResult> ListValuesAsync(string source, SerialValueQuery query, CancellationToken ct = default);

    /// <summary>純記憶體驗證發號機定義並生成前三號預覽樣本（不消耗計數）。</summary>
    /// <param name="definition">欲驗證的發號機定義。</param>
    /// <param name="ct">取消權杖。</param>
    /// <returns>驗證結果、單期容量與預覽樣本。</returns>
    Task<SerialValidationResult> ValidateAsync(SerialDefinition definition, CancellationToken ct = default);

    /// <summary>於目前範疇層驗證並保存發號機定義（取得分散式鎖保護並使快取失效）。</summary>
    /// <param name="definition">欲儲存的發號機定義。</param>
    /// <param name="ct">取消權杖。</param>
    Task SaveAsync(SerialDefinition definition, CancellationToken ct = default);

    /// <summary>從目前範疇層移除覆蓋定義（或刪除全域定義）。</summary>
    /// <param name="name">發號機名稱。</param>
    /// <param name="ct">取消權杖。</param>
    /// <returns>刪除後的階層回復狀態結果。</returns>
    Task<SerialDeleteOutcome> DeleteAsync(string name, CancellationToken ct = default);

    /// <summary>列出目前範疇所有生效中的發號機及其階層來源狀態。</summary>
    /// <param name="ct">取消權杖。</param>
    /// <returns>發號機清單與來源資訊。</returns>
    Task<IReadOnlyList<SerialDispenserInfo>> ListAsync(CancellationToken ct = default);

    /// <summary>查詢目前範疇指定發號機的生效定義與階層來源狀態；不存在時回傳 <c>null</c>。</summary>
    /// <param name="name">發號機名稱。</param>
    /// <param name="ct">取消權杖。</param>
    /// <returns>發號機資訊或 <c>null</c>。</returns>
    Task<SerialDispenserInfo?> GetAsync(string name, CancellationToken ct = default);
}
