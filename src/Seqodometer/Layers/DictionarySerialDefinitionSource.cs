namespace Seqodometer;

/// <summary>基於記憶體字典的唯讀 C 層發號機定義來源實作（適合純 C# 與無組態檔案環境）。</summary>
public sealed class DictionarySerialDefinitionSource : ISerialDefinitionSource
{
    private readonly IReadOnlyDictionary<string, SerialDefinition> _definitions;

    /// <summary>從發號機定義列舉建立唯讀來源。</summary>
    /// <param name="definitions">靜態發號機定義集合。</param>
    public DictionarySerialDefinitionSource(IEnumerable<SerialDefinition> definitions)
    {
        ArgumentNullException.ThrowIfNull(definitions);

        var map = new Dictionary<string, SerialDefinition>(StringComparer.Ordinal);
        foreach (var def in definitions)
        {
            ArgumentNullException.ThrowIfNull(def);
            ArgumentException.ThrowIfNullOrWhiteSpace(def.Name);
            map[def.Name] = def;
        }

        _definitions = map;
    }

    /// <summary>從現有字典建立唯讀來源。</summary>
    /// <param name="definitions">鍵為發號機名稱的定義字典。</param>
    public DictionarySerialDefinitionSource(IReadOnlyDictionary<string, SerialDefinition> definitions)
    {
        ArgumentNullException.ThrowIfNull(definitions);
        _definitions = definitions.ToDictionary(
            static p => p.Key,
            static p => p.Value,
            StringComparer.Ordinal);
    }

    /// <inheritdoc />
    public Task<SerialDefinition?> FindAsync(string name, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ct.ThrowIfCancellationRequested();

        _definitions.TryGetValue(name, out var found);
        return Task.FromResult(found);
    }

    /// <inheritdoc />
    public Task<IReadOnlyList<SerialDefinition>> GetListAsync(CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        return Task.FromResult<IReadOnlyList<SerialDefinition>>(
            [.. _definitions.Values.OrderBy(static d => d.Name, StringComparer.Ordinal)]);
    }
}
