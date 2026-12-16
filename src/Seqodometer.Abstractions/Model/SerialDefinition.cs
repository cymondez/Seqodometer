using System.Text.Json.Serialization;

namespace Seqodometer;

/// <summary>計數重設期間。於任何 <see cref="System.Text.Json.JsonSerializerOptions"/> 下皆以 camelCase 字串序列化。</summary>
[JsonConverter(typeof(JsonCamelCaseEnumConverter<SequencePeriod>))]
public enum SequencePeriod
{
    /// <summary>永不依日期重設。</summary>
    None = 0,

    /// <summary>依西曆年重設（期間鍵 <c>yyyy</c>）。</summary>
    Year = 1,

    /// <summary>依年月重設（期間鍵 <c>yyyy-MM</c>）。</summary>
    Month = 2,

    /// <summary>依年月日重設（期間鍵 <c>yyyy-MM-dd</c>）。</summary>
    Day = 3,
}

/// <summary>計數盤種類。</summary>
[JsonConverter(typeof(JsonCamelCaseEnumConverter<DiskKind>))]
public enum DiskKind
{
    /// <summary>十進位數字盤（<c>0</c>–<c>9</c>）。</summary>
    Digit = 0,

    /// <summary>大寫英文字母盤（<c>A</c>–<c>Z</c>）。</summary>
    Alpha = 1,

    /// <summary>自訂符號集計數盤。</summary>
    Custom = 2,
}

/// <summary>一台發號機的完整定義（前後端 API 契約與儲存層共用此模型）。</summary>
public sealed record SerialDefinition
{
    /// <summary>發號機名稱最大允許字元數。</summary>
    public const int MaxNameLength = 64;

    /// <summary>發號機顯示名稱最大允許字元數。</summary>
    public const int MaxDisplayNameLength = 128;

    /// <summary>發號機唯一識別名稱。</summary>
    public required string Name { get; init; }

    /// <summary>人類可讀顯示名稱（純字串，選填）。</summary>
    public string? DisplayName { get; init; }

    /// <summary>依序組成的格式片段清單。</summary>
    public IReadOnlyList<SerialSegment> Segments { get; init; } = [];

    /// <summary>明確指定之計數重設期間；若為 <c>null</c> 則依日期片段最細單位自動推導。</summary>
    public SequencePeriod? Period { get; init; }

    /// <summary>明確指定之起始計數盤數值字串；為 <c>null</c> 時從偏移量 0 開始。</summary>
    public string? Start { get; init; }
}
