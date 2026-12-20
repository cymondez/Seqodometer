namespace Seqodometer;

/// <summary>基於 .NET <see cref="TimeProvider"/> 與可選目標時區之預設時鐘實作。</summary>
public sealed class SystemSerialClock : ISerialClock
{
    private readonly TimeProvider _timeProvider;
    private readonly TimeZoneInfo _timeZone;

    /// <summary>建立 <see cref="SystemSerialClock"/> 實例。</summary>
    /// <param name="timeProvider">時間提供者；為 <c>null</c> 時預設使用 <see cref="TimeProvider.System"/>。</param>
    /// <param name="timeZone">換算之目標時區；為 <c>null</c> 時使用系統本機時區（<see cref="TimeZoneInfo.Local"/>）。</param>
    public SystemSerialClock(TimeProvider? timeProvider = null, TimeZoneInfo? timeZone = null)
    {
        _timeProvider = timeProvider ?? TimeProvider.System;
        _timeZone = timeZone ?? TimeZoneInfo.Local;
    }

    /// <inheritdoc />
    public ValueTask<DateTimeOffset> GetNowAsync(CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        var utcNow = _timeProvider.GetUtcNow();
        return ValueTask.FromResult(TimeZoneInfo.ConvertTime(utcNow, _timeZone));
    }
}
