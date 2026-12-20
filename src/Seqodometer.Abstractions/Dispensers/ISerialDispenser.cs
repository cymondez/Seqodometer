namespace Seqodometer;

/// <summary>高頻取號句柄：封裝已編譯且可快取的發號規則並執行單次取號。</summary>
public interface ISerialDispenser
{
    /// <summary>發號機識別名稱。</summary>
    string Name { get; }

    /// <summary>原子取得當期下一個完整編號。</summary>
    /// <param name="inputs">提供給動態情境值來源或代碼集的額外參數（選填）。</param>
    /// <param name="ct">取消權杖。</param>
    /// <returns>依片段定義渲染完成的編號字串。</returns>
    Task<string> NextAsync(IReadOnlyDictionary<string, object?>? inputs = null, CancellationToken ct = default);
}
