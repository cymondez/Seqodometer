namespace Seqodometer;

/// <summary>提供取號當下的時間（已換算至目標時區），確保期間推導與編號日期使用同一時間快照。</summary>
public interface ISerialClock
{
    /// <summary>取得當前時間點快照。</summary>
    /// <param name="ct">取消權杖。</param>
    /// <returns>附帶目標時區偏移的時間快照。</returns>
    ValueTask<DateTimeOffset> GetNowAsync(CancellationToken ct = default);
}
