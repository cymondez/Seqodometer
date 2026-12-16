namespace Seqodometer;

/// <summary>值來源清單分頁查詢請求（專屬於發號機值清單，不綁定外部通用分頁套件）。</summary>
/// <param name="Keyword">選填的關鍵字篩選。</param>
/// <param name="Skip">略過筆數（不可為負）。</param>
/// <param name="Take">單次取得筆數（上限為 <see cref="MaxTake"/>）。</param>
public sealed record SerialValueQuery(string? Keyword = null, int Skip = 0, int Take = 20)
{
    /// <summary>單次查詢允許的最大筆數。</summary>
    public const int MaxTake = 100;
}

/// <summary>值來源清單分頁查詢結果。</summary>
/// <param name="Items">當前頁的值選項清單。</param>
/// <param name="TotalCount">符合條件的總筆數。</param>
public sealed record SerialValueListResult(IReadOnlyList<SerialValueOption> Items, int TotalCount);
