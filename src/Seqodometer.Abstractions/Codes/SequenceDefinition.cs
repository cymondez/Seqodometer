namespace Seqodometer;

/// <summary>宣告式靜態樣板流水號定義。</summary>
/// <param name="Name">流水號規則識別名稱。</param>
/// <param name="Template">格式樣板字串（例如 <c>M-{yyyy}-{seq:4}</c>）。</param>
/// <param name="Overflow">超出預設流水號位數上限時的溢位策略，預設為 <see cref="SequenceOverflow.Widen"/>。</param>
public sealed record SequenceDefinition(
    string Name,
    string Template,
    SequenceOverflow Overflow = SequenceOverflow.Widen);
