namespace Seqodometer;

/// <summary>結構化驗證錯誤項目（語系無關的穩定錯誤代碼與格式參數）。</summary>
/// <param name="Code">穩定錯誤識別碼。</param>
/// <param name="Arguments">供格式化人類可讀訊息使用之位置參數。</param>
public sealed record SerialValidationError(
    string Code,
    IReadOnlyList<object?> Arguments);

/// <summary>將結構化驗證錯誤轉為人類可讀訊息的格式化埠（核心內建 <c>en</c> 與 <c>zh-Hant</c>）。</summary>
public interface ISerialMessageFormatter
{
    /// <summary>依目前文化特性將結構化錯誤轉換為人類可讀訊息。</summary>
    /// <param name="error">結構化驗證錯誤項目。</param>
    /// <returns>格式化後的錯誤訊息字串。</returns>
    string Format(SerialValidationError error);
}
