using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;

namespace Seqodometer;

/// <summary>
/// 橋接 <see cref="IConfiguration"/> 的唯讀 C 層發號機定義來源實作
/// （支援結構化組態區段與 JSON 字串兩種組態寫法）。
/// </summary>
public sealed class ConfigurationSerialDefinitionSource : ISerialDefinitionSource
{
    private readonly IConfiguration _configuration;
    private readonly IOptions<SeqodometerConfigurationOptions> _options;

    /// <summary>建立 <see cref="ConfigurationSerialDefinitionSource"/> 實例。</summary>
    public ConfigurationSerialDefinitionSource(
        IConfiguration configuration,
        IOptions<SeqodometerConfigurationOptions> options)
    {
        _configuration = configuration ?? throw new ArgumentNullException(nameof(configuration));
        _options = options ?? throw new ArgumentNullException(nameof(options));
    }

    /// <inheritdoc />
    public Task<SerialDefinition?> FindAsync(string name, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ct.ThrowIfCancellationRequested();

        var sectionPath = _options.Value.ConfigurationSectionPath;
        if (string.IsNullOrWhiteSpace(sectionPath))
        {
            return Task.FromResult<SerialDefinition?>(null);
        }

        var root = _configuration.GetSection(sectionPath);
        if (!root.Exists())
        {
            return Task.FromResult<SerialDefinition?>(null);
        }

        var child = root.GetSection(name);
        if (!child.Exists())
        {
            return Task.FromResult<SerialDefinition?>(null);
        }

        return Task.FromResult(DeserializeSection(name, child));
    }

    /// <inheritdoc />
    public Task<IReadOnlyList<SerialDefinition>> GetListAsync(CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();

        var sectionPath = _options.Value.ConfigurationSectionPath;
        if (string.IsNullOrWhiteSpace(sectionPath))
        {
            return Task.FromResult<IReadOnlyList<SerialDefinition>>([]);
        }

        var root = _configuration.GetSection(sectionPath);
        if (!root.Exists())
        {
            return Task.FromResult<IReadOnlyList<SerialDefinition>>([]);
        }

        var list = new List<SerialDefinition>();
        foreach (var child in root.GetChildren())
        {
            var def = DeserializeSection(child.Key, child);
            if (def is not null)
            {
                list.Add(def);
            }
        }

        list.Sort(static (a, b) => StringComparer.Ordinal.Compare(a.Name, b.Name));
        return Task.FromResult<IReadOnlyList<SerialDefinition>>(list);
    }

    private static SerialDefinition? DeserializeSection(string key, IConfigurationSection section)
    {
        JsonObject? obj = null;

        if (!string.IsNullOrWhiteSpace(section.Value))
        {
            var parsed = JsonNode.Parse(section.Value);
            obj = parsed as JsonObject;
        }
        else if (ConvertSectionToJsonNode(section) is JsonObject converted)
        {
            obj = converted;
        }

        if (obj is null)
        {
            return null;
        }

        if (!obj.ContainsKey("name") && !obj.ContainsKey("Name"))
        {
            obj["name"] = key;
        }

        return obj.Deserialize<SerialDefinition>(SerialJson.Options);
    }

    private static JsonNode? ConvertSectionToJsonNode(IConfigurationSection section, string? propertyName = null)
    {
        var children = section.GetChildren().ToArray();
        if (children.Length == 0)
        {
            return ParseScalar(section.Value, propertyName);
        }

        // Treat strictly contiguous numeric 0..N-1 sequential keys as a JSON array
        var allSequentialIndices = true;
        var indexed = new SortedDictionary<int, IConfigurationSection>();
        foreach (var child in children)
        {
            if (int.TryParse(child.Key, NumberStyles.None, CultureInfo.InvariantCulture, out var idx))
            {
                indexed[idx] = child;
            }
            else
            {
                allSequentialIndices = false;
                break;
            }
        }

        if (allSequentialIndices
            && indexed.Count == children.Length
            && indexed.Count > 0
            && indexed.Keys.First() == 0
            && indexed.Keys.Last() == children.Length - 1)
        {
            var array = new JsonArray();
            foreach (var item in indexed.Values)
            {
                array.Add(ConvertSectionToJsonNode(item));
            }
            return array;
        }

        var obj = new JsonObject();
        foreach (var child in children)
        {
            obj[child.Key] = ConvertSectionToJsonNode(child, child.Key);
        }
        return obj;
    }

    private static JsonNode? ParseScalar(string? value, string? propertyName)
    {
        if (value is null)
        {
            return null;
        }

        if (string.Equals(propertyName, "inKey", StringComparison.OrdinalIgnoreCase))
        {
            if (string.Equals(value, "true", StringComparison.OrdinalIgnoreCase))
            {
                return JsonValue.Create(true);
            }

            if (string.Equals(value, "false", StringComparison.OrdinalIgnoreCase))
            {
                return JsonValue.Create(false);
            }
        }

        return JsonValue.Create(value);
    }
}
