namespace Seqodometer;

/// <summary>靜態樣板流水號超過預設位數上限時的處理策略。</summary>
public enum SequenceOverflow
{
    /// <summary>自動加寬流水號位數以容納較大序號（例如 9999 之後產生 10000）。</summary>
    Widen = 0,

    /// <summary>拒絕發號且不消耗計數，並拋出 <see cref="SequenceOverflowException"/>。</summary>
    Throw = 1,
}
