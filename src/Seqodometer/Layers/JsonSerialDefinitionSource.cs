using System.Text.Json;

namespace Seqodometer;

/// <summary>從 JSON 文字（物件字典或陣列格式）載入的唯讀 C 層發號機定義來源實作。</summary>
public sealed class JsonSerialDefinitionSource : ISerialDefinitionSource
{
    private readonly DictionarySerialDefinitionSource _inner;

    /// <summary>從 JSON 字串解析發號機定義集合（支援物件映射或物件陣列格式）。</summary>
    /// <param name="json">符合 <see cref="SerialJson.Options"/> 契約的 JSON 字串。</param>
    /// <param name="options">選填的自訂 <see cref="JsonSerializerOptions"/>。</param>
    public JsonSerialDefinitionSource(string json, JsonSerializerOptions? options = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(json);
        var effectiveOptions = options ?? SerialJson.Options;

        using var doc = JsonDocument.Parse(json);
        var definitions = new List<SerialDefinition>();

        switch (doc.RootElement.ValueKind)
        {
            case JsonValueKind.Array:
                foreach (var item in doc.RootElement.EnumerateArray())
                {
                    var def = item.Deserialize<SerialDefinition>(effectiveOptions)
                        ?? throw new JsonException("Array element cannot deserialize to SerialDefinition.");
                    definitions.Add(def);
                }
                break;

            case JsonValueKind.Object:
                foreach (var prop in doc.RootElement.EnumerateObject())
                {
                    var def = ParseNamedObject(prop.Name, prop.Value, effectiveOptions);
                    definitions.Add(def);
                }
                break;

            default:
                throw new JsonException($"Expected JSON object or array for dispenser definitions, got {doc.RootElement.ValueKind}.");
        }

        _inner = new DictionarySerialDefinitionSource(definitions);
    }

    /// <inheritdoc />
    public Task<SerialDefinition?> FindAsync(string name, CancellationToken ct = default)
        => _inner.FindAsync(name, ct);

    /// <inheritdoc />
    public Task<IReadOnlyList<SerialDefinition>> GetListAsync(CancellationToken ct = default)
        => _inner.GetListAsync(ct);

    private static SerialDefinition ParseNamedObject(
        string fallbackName,
        JsonElement element,
        JsonSerializerOptions options)
    {
        if (element.ValueKind != JsonValueKind.Object)
        {
            throw new JsonException($"Dispenser '{fallbackName}' definition must be a JSON object.");
        }

        string? displayName = null;
        SequencePeriod? period = null;
        string? start = null;
        IReadOnlyList<SerialSegment> segments = [];
        var name = fallbackName;

        foreach (var prop in element.EnumerateObject())
        {
            if (prop.Name.Equals("name", StringComparison.OrdinalIgnoreCase) && prop.Value.ValueKind == JsonValueKind.String)
            {
                var explicitName = prop.Value.GetString();
                if (!string.IsNullOrWhiteSpace(explicitName))
                {
                    name = explicitName;
                }
            }
            else if (prop.Name.Equals("displayName", StringComparison.OrdinalIgnoreCase))
            {
                displayName = prop.Value.ValueKind == JsonValueKind.Null ? null : prop.Value.GetString();
            }
            else if (prop.Name.Equals("period", StringComparison.OrdinalIgnoreCase) && prop.Value.ValueKind != JsonValueKind.Null)
            {
                period = prop.Value.Deserialize<SequencePeriod>(options);
            }
            else if (prop.Name.Equals("start", StringComparison.OrdinalIgnoreCase))
            {
                start = prop.Value.ValueKind == JsonValueKind.Null ? null : prop.Value.GetString();
            }
            else if (prop.Name.Equals("segments", StringComparison.OrdinalIgnoreCase))
            {
                segments = prop.Value.Deserialize<IReadOnlyList<SerialSegment>>(options) ?? [];
            }
        }

        return new SerialDefinition
        {
            Name = name,
            DisplayName = displayName,
            Segments = segments,
            Period = period,
            Start = start,
        };
    }
}
