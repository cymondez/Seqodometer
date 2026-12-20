namespace Seqodometer;

/// <summary>發號機建構元件型錄：描述所有可用計數盤、欄位值來源與重設期間選項。</summary>
/// <param name="Disks">可用的計數盤選項。</param>
/// <param name="ValueSources">已註冊的欄位值來源中繼資料。</param>
/// <param name="Periods">支援的重設期間列表。</param>
public sealed record SerialCatalog(
    IReadOnlyList<SerialDiskOption> Disks,
    IReadOnlyList<SerialValueSourceInfo> ValueSources,
    IReadOnlyList<SequencePeriod> Periods);

/// <summary>計數盤型錄描述項目。</summary>
/// <param name="Kind">計數盤種類。</param>
/// <param name="Symbols">內建或預設符號集（自訂盤為 <c>null</c>）。</param>
public sealed record SerialDiskOption(DiskKind Kind, IReadOnlyList<string>? Symbols);

/// <summary>已註冊欄位值來源的中繼資料描述。</summary>
/// <param name="Name">值來源識別名稱。</param>
/// <param name="DisplayName">顯示名稱（選填）。</param>
/// <param name="Kind">值來源類型（靜態代碼集或動態情境）。</param>
/// <param name="IsListable">是否支援透過 <c>ListValuesAsync</c> 分頁查詢候選值。</param>
/// <param name="Members">若為靜態代碼集，包含所有預先宣告成員；動態來源則為 <c>null</c>。</param>
public sealed record SerialValueSourceInfo(
    string Name,
    string? DisplayName,
    SerialValueSourceKind Kind,
    bool IsListable,
    IReadOnlyList<SerialValueOption>? Members);

/// <summary>發號機定義驗證結果與前三號模擬預覽。</summary>
/// <param name="Errors">結構化驗證錯誤清單。</param>
/// <param name="Messages">格式化後的人類可讀錯誤訊息清單。</param>
/// <param name="Capacity">單一期／單分桶下的總容量（驗證失敗或計算溢位時為 <c>null</c>）。</param>
/// <param name="Samples">驗證通過時產生的前三號預覽樣本；驗證失敗時為空清單。</param>
public sealed record SerialValidationResult(
    IReadOnlyList<SerialValidationError> Errors,
    IReadOnlyList<string> Messages,
    long? Capacity,
    IReadOnlyList<string> Samples)
{
    /// <summary>定義是否通過全部驗證規則。</summary>
    public bool IsValid => Errors.Count == 0;
}

/// <summary>當前有效發號機定義的來源層級狀態。</summary>
public enum SerialDispenserOrigin
{
    /// <summary>僅存在於當前目標範疇層本身的獨立定義。</summary>
    Own = 0,

    /// <summary>繼承自下層（全域／組態／程式碼預設），當前範疇未覆蓋。</summary>
    Inherited = 1,

    /// <summary>當前目標範疇有儲存定義，並整棵覆蓋了較低層級的同名定義。</summary>
    Overridden = 2,
}

/// <summary>刪除發號機定義後產生的狀態轉換結果。</summary>
public enum SerialDeleteOutcome
{
    /// <summary>任何層級皆找不到該發號機定義。</summary>
    NotFound = 0,

    /// <summary>已從當前層刪除，且下層無任何後備定義，發號機已完全移除。</summary>
    Deleted = 1,

    /// <summary>已移除當前層的覆蓋定義，生效規則自動回復為下層繼承定義。</summary>
    RevertedToInherited = 2,

    /// <summary>當前層原本就沒有獨立覆蓋定義（目前僅為繼承狀態），不異動下層定義。</summary>
    Inherited = 3,
}

/// <summary>發號機生效定義及其階層來源狀態。</summary>
/// <param name="Definition">目前生效的發號機完整定義。</param>
/// <param name="Origin">生效定義之來源狀態。</param>
public sealed record SerialDispenserInfo(SerialDefinition Definition, SerialDispenserOrigin Origin);
