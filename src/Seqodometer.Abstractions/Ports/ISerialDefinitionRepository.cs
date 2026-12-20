namespace Seqodometer;

/// <summary>發號機定義倉儲埠：直接以完整的 <see cref="SerialDefinition"/> 進行讀寫與管理。</summary>
public interface ISerialDefinitionRepository
{
    /// <summary>讀取指定範疇層本身（不含跨層繼承）的單台發號機定義。</summary>
    /// <param name="name">發號機識別名稱。</param>
    /// <param name="scope">目標隔離範疇；為 <c>null</c> 表示全域層。</param>
    /// <param name="ct">取消權杖。</param>
    /// <returns>找到的定義；若該層未定義則回傳 <c>null</c>。</returns>
    Task<SerialDefinition?> FindAsync(string name, string? scope = null, CancellationToken ct = default);

    /// <summary>列出指定範疇層本身的所有發號機定義。</summary>
    /// <param name="scope">目標隔離範疇；為 <c>null</c> 表示全域層。</param>
    /// <param name="ct">取消權杖。</param>
    /// <returns>該層所有發號機定義清單。</returns>
    Task<IReadOnlyList<SerialDefinition>> GetListAsync(string? scope = null, CancellationToken ct = default);

    /// <summary>在指定範疇層新增或整棵覆蓋儲存一台發號機定義。</summary>
    /// <param name="definition">完整的發號機定義。</param>
    /// <param name="scope">目標隔離範疇；為 <c>null</c> 表示全域層。</param>
    /// <param name="ct">取消權杖。</param>
    Task SaveAsync(SerialDefinition definition, string? scope = null, CancellationToken ct = default);

    /// <summary>刪除指定範疇層的發號機定義；存在並刪除回傳 <c>true</c>，否則回傳 <c>false</c>。</summary>
    /// <param name="name">發號機識別名稱。</param>
    /// <param name="scope">目標隔離範疇；為 <c>null</c> 表示全域層。</param>
    /// <param name="ct">取消權杖。</param>
    /// <returns>是否實際刪除了該層定義。</returns>
    Task<bool> DeleteAsync(string name, string? scope = null, CancellationToken ct = default);
}
