namespace Seqodometer;

/// <summary>發號機高頻解析工廠（執行四階定義解析並維護不可變樣板快取）。</summary>
public interface ISerialDispenserFactory
{
    /// <summary>取得指定名稱的發號機；若於所有階層均未定義則拋出 <see cref="SerialDispenserNotFoundException"/>。</summary>
    /// <param name="name">發號機名稱。</param>
    /// <param name="ct">取消權杖。</param>
    /// <returns>高頻取號句柄。</returns>
    Task<ISerialDispenser> GetAsync(string name, CancellationToken ct = default);

    /// <summary>嘗試取得指定名稱的發號機；若未定義則回傳 <c>null</c>。</summary>
    /// <param name="name">發號機名稱。</param>
    /// <param name="ct">取消權杖。</param>
    /// <returns>高頻取號句柄或 <c>null</c>。</returns>
    Task<ISerialDispenser?> FindAsync(string name, CancellationToken ct = default);
}
