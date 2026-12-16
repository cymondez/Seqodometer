namespace Seqodometer;

/// <summary>宣告式靜態流水號產生門面（適用如 <c>M-{yyyy}-{seq:4}</c> 之固定樣板規則）。</summary>
public interface ISequenceCodeGenerator
{
    /// <summary>原子取得下一個依指定靜態樣板格式化之流水號。</summary>
    /// <param name="name">已註冊的靜態流水號規則名稱。</param>
    /// <param name="ct">取消權杖。</param>
    /// <returns>格式化後的流水號字串。</returns>
    Task<string> NextAsync(string name, CancellationToken ct = default);
}
