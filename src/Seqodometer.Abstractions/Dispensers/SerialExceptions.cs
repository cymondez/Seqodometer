namespace Seqodometer;

/// <summary>Seqodometer 核心領域與操作例外的基底型別。</summary>
public class SeqodometerException : InvalidOperationException
{
    /// <summary>建立 <see cref="SeqodometerException"/> 實例。</summary>
    /// <param name="message">錯誤描述訊息。</param>
    public SeqodometerException(string message) : base(message) { }

    /// <summary>建立包含內部例外的 <see cref="SeqodometerException"/> 實例。</summary>
    /// <param name="message">錯誤描述訊息。</param>
    /// <param name="innerException">引發此例外的原始例外。</param>
    public SeqodometerException(string message, Exception? innerException) : base(message, innerException) { }
}

/// <summary>當找不到指定名稱的發號機定義時拋出。</summary>
public sealed class SerialDispenserNotFoundException : SeqodometerException
{
    /// <summary>找不到的發號機名稱。</summary>
    public string DispenserName { get; }

    /// <summary>建立 <see cref="SerialDispenserNotFoundException"/> 實例。</summary>
    /// <param name="dispenserName">發號機名稱。</param>
    public SerialDispenserNotFoundException(string dispenserName)
        : base($"Serial dispenser '{dispenserName}' was not found.")
    {
        DispenserName = dispenserName;
    }
}

/// <summary>當發號機在當期與指定分桶鍵值下的號碼容量已耗盡時拋出。</summary>
public sealed class SerialExhaustedException : SeqodometerException
{
    /// <summary>耗盡容量的發號機名稱。</summary>
    public string DispenserName { get; }

    /// <summary>計數期間鍵。</summary>
    public string? Period { get; }

    /// <summary>建立 <see cref="SerialExhaustedException"/> 實例。</summary>
    /// <param name="dispenserName">發號機名稱。</param>
    /// <param name="period">期間鍵。</param>
    public SerialExhaustedException(string dispenserName, string? period)
        : base(period is null
            ? $"Serial dispenser '{dispenserName}' has exhausted its capacity."
            : $"Serial dispenser '{dispenserName}' has exhausted its capacity for period '{period}'.")
    {
        DispenserName = dispenserName;
        Period = period;
    }
}

/// <summary>當發號機定義驗證失敗而嘗試儲存時拋出。</summary>
public sealed class SerialValidationException : SeqodometerException
{
    /// <summary>結構化驗證錯誤清單。</summary>
    public IReadOnlyList<SerialValidationError> Errors { get; }

    /// <summary>人類可讀錯誤訊息清單。</summary>
    public IReadOnlyList<string> Messages { get; }

    /// <summary>建立 <see cref="SerialValidationException"/> 實例。</summary>
    /// <param name="errors">結構化錯誤清單。</param>
    /// <param name="messages">格式化錯誤訊息清單。</param>
    public SerialValidationException(
        IReadOnlyList<SerialValidationError> errors,
        IReadOnlyList<string> messages)
        : base(messages is { Count: > 0 }
            ? string.Join(Environment.NewLine, messages)
            : "Serial dispenser definition validation failed.")
    {
        Errors = errors;
        Messages = messages;
    }
}

/// <summary>當找不到指定的靜態流水號樣板規則時拋出。</summary>
public sealed class SequenceNotFoundException : SeqodometerException
{
    /// <summary>找不到的靜態流水號規則名稱。</summary>
    public string SequenceName { get; }

    /// <summary>建立 <see cref="SequenceNotFoundException"/> 實例。</summary>
    /// <param name="sequenceName">規則名稱。</param>
    public SequenceNotFoundException(string sequenceName)
        : base($"Sequence definition '{sequenceName}' was not found.")
    {
        SequenceName = sequenceName;
    }
}

/// <summary>當靜態流水號設定為 <see cref="SequenceOverflow.Throw"/> 且序號達到位數上限時拋出。</summary>
public sealed class SequenceOverflowException : SeqodometerException
{
    /// <summary>溢位的靜態流水號規則名稱。</summary>
    public string SequenceName { get; }

    /// <summary>計數期間鍵。</summary>
    public string? Period { get; }

    /// <summary>建立 <see cref="SequenceOverflowException"/> 實例。</summary>
    /// <param name="sequenceName">規則名稱。</param>
    /// <param name="period">期間鍵。</param>
    public SequenceOverflowException(string sequenceName, string? period)
        : base(period is null
            ? $"Sequence '{sequenceName}' has overflowed its configured digit limit."
            : $"Sequence '{sequenceName}' has overflowed its configured digit limit for period '{period}'.")
    {
        SequenceName = sequenceName;
        Period = period;
    }
}

/// <summary>當查詢或引用尚未註冊之動態／靜態欄位值來源時拋出。</summary>
public sealed class SerialValueSourceNotFoundException : SeqodometerException
{
    /// <summary>找不到的值來源名稱。</summary>
    public string SourceName { get; }

    /// <summary>建立 <see cref="SerialValueSourceNotFoundException"/> 實例。</summary>
    /// <param name="sourceName">值來源名稱。</param>
    public SerialValueSourceNotFoundException(string sourceName)
        : base($"Serial value source '{sourceName}' is not registered.")
    {
        SourceName = sourceName;
    }
}
