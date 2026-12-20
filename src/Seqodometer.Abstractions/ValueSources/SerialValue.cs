namespace Seqodometer;

/// <summary>欄位值來源回傳結果：<see cref="Key"/> 參與計數分桶，<see cref="Text"/> 印製於單號字串。</summary>
/// <param name="Key">用於序列雜湊分桶的穩定識別鍵。</param>
/// <param name="Text">顯示並印製於編號中的實際文字。</param>
public sealed record SerialValue(string Key, string Text)
{
    /// <summary>以相同字串同時作為識別鍵與顯示文字。</summary>
    /// <param name="text">識別鍵與顯示文字。</param>
    public SerialValue(string text) : this(text, text) { }
}

/// <summary>供選擇的欄位值選項項目。</summary>
/// <param name="Key">穩定識別鍵。</param>
/// <param name="Text">顯示並印製於單號中的文字。</param>
/// <param name="DisplayName">管理介面的顯示標籤（選填）。</param>
public sealed record SerialValueOption(string Key, string Text, string? DisplayName = null);

/// <summary>靜態代碼集欄位成員定義。</summary>
/// <param name="Key">穩定識別鍵（例如列舉名稱或代碼）。</param>
/// <param name="Text">印製於單號的代碼文字。</param>
/// <param name="DisplayName">顯示名稱（選填）。</param>
public sealed record SerialCodeSetMember(string Key, string Text, string? DisplayName = null);

/// <summary>值來源類型。</summary>
public enum SerialValueSourceKind
{
    /// <summary>啟動時宣告的靜態代碼集合。</summary>
    CodeSet = 0,

    /// <summary>執行期動態解析之情境欄位值來源。</summary>
    ContextValue = 1,
}
