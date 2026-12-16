namespace Seqodometer;

/// <summary>序列識別欄位與儲存長度的系統限制常數。</summary>
public static class SequenceNumberLimits
{
    /// <summary>計數序列鍵名最大長度。</summary>
    public const int NameLength = 128;

    /// <summary>重設期間鍵最大長度。</summary>
    public const int PeriodLength = 64;

    /// <summary>隔離範疇識別碼最大長度。</summary>
    public const int ScopeLength = 64;
}
