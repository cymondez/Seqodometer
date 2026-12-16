namespace Seqodometer;

/// <summary>外部／組態（C 層）唯讀發號機定義來源埠；可由字典、JSON 或組態系統橋接實作。</summary>
public interface ISerialDefinitionSource
{
    /// <summary>依名稱查詢外部定義來源中的發號機設定。</summary>
    /// <param name="name">發號機識別名稱。</param>
    /// <param name="ct">取消權杖。</param>
    /// <returns>找到的定義；未定義則回傳 <c>null</c>。</returns>
    Task<SerialDefinition?> FindAsync(string name, CancellationToken ct = default);

    /// <summary>列出此外部定義來源中所有發號機設定。</summary>
    /// <param name="ct">取消權杖。</param>
    /// <returns>唯讀定義清單。</returns>
    Task<IReadOnlyList<SerialDefinition>> GetListAsync(CancellationToken ct = default);
}
