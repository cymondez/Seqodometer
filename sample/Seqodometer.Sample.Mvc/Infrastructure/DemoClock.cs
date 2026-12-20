using System.Globalization;

namespace Seqodometer.Sample.Mvc.Infrastructure;

/// <summary>示範時鐘：預設採用系統時間，並可於測試時依使用者選定的示範日期評估跨日重編效果。</summary>
public sealed class DemoClock(IHttpContextAccessor httpContextAccessor) : ISerialClock
{
    public const string DateCookieName = "seq_demo_date";

    public ValueTask<DateTimeOffset> GetNowAsync(CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        var now = DateTimeOffset.Now;

        var rawDate = httpContextAccessor.HttpContext?.Request.Cookies[DateCookieName];
        if (!string.IsNullOrWhiteSpace(rawDate)
            && DateOnly.TryParseExact(rawDate.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var dateOnly))
        {
            var custom = new DateTimeOffset(dateOnly.ToDateTime(TimeOnly.FromDateTime(now.DateTime)), now.Offset);
            return ValueTask.FromResult(custom);
        }

        return ValueTask.FromResult(now);
    }

    public string? GetActiveDemoDateString()
        => httpContextAccessor.HttpContext?.Request.Cookies[DateCookieName];
}
