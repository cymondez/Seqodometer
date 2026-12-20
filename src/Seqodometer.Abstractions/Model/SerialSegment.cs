using System.Text.Json.Serialization;

namespace Seqodometer;

/// <summary>發號機格式片段基底模型（<c>type</c> 鑑別欄位可位於 JSON 物件任意位置）。</summary>
[JsonConverter(typeof(SerialSegmentJsonConverter))]
public abstract record SerialSegment;

/// <summary>固定常值文字片段。</summary>
/// <param name="Text">固定輸出之常值文字。</param>
public sealed record LiteralSegment(string Text) : SerialSegment;

/// <summary>日期時間格式化片段（使用單次時鐘快照與 .NET 日期格式字串）。</summary>
/// <param name="Format">日期格式字串（例如 <c>yyyyMMdd</c>、<c>yyMM</c>）。</param>
public sealed record DateSegment(string Format) : SerialSegment;

/// <summary>動態欄位取值片段。</summary>
/// <param name="Source">已註冊的欄位值來源識別名。</param>
/// <param name="InKey">是否將欄位的 <see cref="SerialValue.Key"/> 納入計數序列分桶雜湊。</param>
public sealed record FieldSegment(string Source, bool InKey = false) : SerialSegment;

/// <summary>混合基數計數盤片段。</summary>
/// <param name="Kind">計數盤類型。</param>
/// <param name="Symbols">當 <see cref="Kind"/> 為 <see cref="DiskKind.Custom"/> 時之符號表；其餘類型為 <c>null</c>。</param>
public sealed record DiskSegment(
    DiskKind Kind,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    IReadOnlyList<string>? Symbols = null) : SerialSegment
{
    /// <summary>標準十進位數字盤（<c>0</c>–<c>9</c>）。</summary>
    public static DiskSegment Digit { get; } = new(DiskKind.Digit);

    /// <summary>標準大寫英文字母盤（<c>A</c>–<c>Z</c>）。</summary>
    public static DiskSegment Alpha { get; } = new(DiskKind.Alpha);

    /// <summary>建立支援多字元符號的自訂進位盤。</summary>
    /// <param name="symbols">依序排列之符號清單。</param>
    /// <returns>自訂進位盤片段。</returns>
    public static DiskSegment Custom(params string[] symbols)
        => new(DiskKind.Custom, symbols ?? []);

    /// <summary>以單一字串內的每個字元作為符號集建立自訂進位盤。</summary>
    /// <param name="symbols">由單字元依序組成的符號字串。</param>
    /// <returns>自訂進位盤片段。</returns>
    public static DiskSegment CustomChars(string symbols)
        => new(DiskKind.Custom, [.. (symbols ?? string.Empty).Select(static c => c.ToString())]);
}
