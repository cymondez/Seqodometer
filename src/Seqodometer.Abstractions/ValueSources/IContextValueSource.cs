namespace Seqodometer;

/// <summary>動態情境值來源介面（支援建構子 DI 注入或純 C# 工廠委派建立）。</summary>
public interface IContextValueSource
{
    /// <summary>依取號上下文非同步解析欄位識別鍵與印製文字。</summary>
    /// <param name="context">取號上下文。</param>
    /// <param name="ct">取消權杖。</param>
    /// <returns>包含分桶識別鍵與輸出文字的欄位結果。</returns>
    Task<SerialValue> ResolveAsync(SerialValueContext context, CancellationToken ct = default);
}

/// <summary>支援後台管理端分頁挑選候選值的動態值來源擴充介面。</summary>
public interface IListableContextValueSource : IContextValueSource
{
    /// <summary>分頁查詢可選欄位值清單。</summary>
    /// <param name="query">分頁與關鍵字查詢參數。</param>
    /// <param name="ct">取消權杖。</param>
    /// <returns>候選值選項與總筆數。</returns>
    Task<SerialValueListResult> ListAsync(SerialValueQuery query, CancellationToken ct = default);
}
