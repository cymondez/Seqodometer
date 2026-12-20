namespace Seqodometer;

/// <summary>DI 宿主環境下的組態區段路徑與程式碼層級（D 層）預設規則選項。</summary>
public sealed class SeqodometerConfigurationOptions
{
    private readonly Dictionary<string, SerialDefinition> _codeDefaults = new(StringComparer.Ordinal);

    /// <summary>從 <see cref="Microsoft.Extensions.Configuration.IConfiguration"/> 讀取 C 層發號機定義的區段路徑，預設為 <c>"Seqodometer:Dispensers"</c>。</summary>
    public string ConfigurationSectionPath { get; set; } = "Seqodometer:Dispensers";

    /// <summary>定義倉儲記憶體快取存活時間（未設定表示停用快取）。</summary>
    public TimeSpan? DefinitionCacheTtl { get; set; }

    /// <summary>程式碼層級（D 層）發號機預設定義集合。</summary>
    public IReadOnlyDictionary<string, SerialDefinition> CodeDefaults => _codeDefaults;

    /// <summary>註冊或更新程式碼層級發號機預設定義。</summary>
    public void SetCodeDefault(SerialDefinition definition)
    {
        ArgumentNullException.ThrowIfNull(definition);
        ArgumentException.ThrowIfNullOrWhiteSpace(definition.Name);
        _codeDefaults[definition.Name] = definition;
    }
}
