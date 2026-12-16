namespace Seqodometer;

/// <summary>識別一條計數序列的純值物件（無主鍵、無資料表 Entity 假設）。</summary>
/// <param name="Name">序列鍵名，長度上限為 <see cref="SequenceNumberLimits.NameLength"/>。</param>
/// <param name="Period">重設期間鍵（例如 <c>2027</c>、<c>2027-10-12</c>）；不重設為 <c>null</c>。</param>
/// <param name="Scope">隔離範疇（例如租戶碼或廠區碼）；全域／單體為 <c>null</c>。</param>
public readonly record struct SequenceCounterKey(
    string Name,
    string? Period = null,
    string? Scope = null);
