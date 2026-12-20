using System.Text.Json;
using System.Text.Json.Serialization;

namespace Seqodometer;

/// <summary>提供 <see cref="SerialDefinition"/> 與片段多型合約共用之預設 JSON 序列化組態。</summary>
public static class SerialJson
{
    /// <summary>標準 Web camelCase（不區分大小寫）之預配置 JSON 選項。</summary>
    public static JsonSerializerOptions Options { get; } = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };
}

/// <summary>
/// 位置無關之 <see cref="SerialSegment"/> 多型 JSON 轉換器。
/// <c>type</c> 鑑別屬性可位於 JSON 物件內的任何順序位置。
/// </summary>
public sealed class SerialSegmentJsonConverter : JsonConverter<SerialSegment>
{
    /// <inheritdoc />
    public override SerialSegment Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        using var doc = JsonDocument.ParseValue(ref reader);
        var root = doc.RootElement;
        if (root.ValueKind != JsonValueKind.Object)
        {
            throw new JsonException($"Expected JSON object for {nameof(SerialSegment)}, got {root.ValueKind}.");
        }

        if (!TryGetPropertyIgnoreCase(root, "type", out var typeProp) || typeProp.ValueKind != JsonValueKind.String)
        {
            throw new JsonException($"{nameof(SerialSegment)} requires a string 'type' discriminator.");
        }

        var typeName = typeProp.GetString()?.Trim().ToLowerInvariant();
        return typeName switch
        {
            "literal" => ReadLiteral(root),
            "date" => ReadDate(root),
            "field" => ReadField(root),
            "disk" => ReadDisk(root, options),
            _ => throw new JsonException($"Unsupported {nameof(SerialSegment)} type '{typeProp.GetString()}'."),
        };
    }

    /// <inheritdoc />
    public override void Write(Utf8JsonWriter writer, SerialSegment value, JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(value);

        writer.WriteStartObject();
        switch (value)
        {
            case LiteralSegment literal:
                writer.WriteString("type", "literal");
                writer.WriteString("text", literal.Text);
                break;

            case DateSegment date:
                writer.WriteString("type", "date");
                writer.WriteString("format", date.Format);
                break;

            case FieldSegment field:
                writer.WriteString("type", "field");
                writer.WriteString("source", field.Source);
                if (field.InKey)
                {
                    writer.WriteBoolean("inKey", true);
                }
                break;

            case DiskSegment disk:
                writer.WriteString("type", "disk");
                writer.WritePropertyName("kind");
                JsonSerializer.Serialize(writer, disk.Kind, options);
                if (disk.Symbols is not null)
                {
                    writer.WritePropertyName("symbols");
                    JsonSerializer.Serialize(writer, disk.Symbols, options);
                }
                break;

            default:
                throw new JsonException($"Unknown {nameof(SerialSegment)} subtype '{value.GetType().Name}'.");
        }

        writer.WriteEndObject();
    }

    private static LiteralSegment ReadLiteral(JsonElement root)
    {
        if (!TryGetPropertyIgnoreCase(root, "text", out var textProp) || textProp.ValueKind != JsonValueKind.String)
        {
            throw new JsonException("Literal segment requires a string 'text' property.");
        }

        return new LiteralSegment(textProp.GetString()!);
    }

    private static DateSegment ReadDate(JsonElement root)
    {
        if (!TryGetPropertyIgnoreCase(root, "format", out var formatProp) || formatProp.ValueKind != JsonValueKind.String)
        {
            throw new JsonException("Date segment requires a string 'format' property.");
        }

        return new DateSegment(formatProp.GetString()!);
    }

    private static FieldSegment ReadField(JsonElement root)
    {
        if (!TryGetPropertyIgnoreCase(root, "source", out var sourceProp) || sourceProp.ValueKind != JsonValueKind.String)
        {
            throw new JsonException("Field segment requires a string 'source' property.");
        }

        var inKey = false;
        if (TryGetPropertyIgnoreCase(root, "inKey", out var inKeyProp) && inKeyProp.ValueKind != JsonValueKind.Null)
        {
            inKey = inKeyProp.ValueKind switch
            {
                JsonValueKind.True => true,
                JsonValueKind.False => false,
                _ => throw new JsonException("Field segment 'inKey' property must be boolean."),
            };
        }

        return new FieldSegment(sourceProp.GetString()!, inKey);
    }

    private static DiskSegment ReadDisk(JsonElement root, JsonSerializerOptions options)
    {
        if (!TryGetPropertyIgnoreCase(root, "kind", out var kindProp))
        {
            throw new JsonException("Disk segment requires a 'kind' property.");
        }

        var kind = JsonSerializer.Deserialize<DiskKind>(kindProp.GetRawText(), options);

        IReadOnlyList<string>? symbols = null;
        if (TryGetPropertyIgnoreCase(root, "symbols", out var symbolsProp) && symbolsProp.ValueKind != JsonValueKind.Null)
        {
            if (symbolsProp.ValueKind != JsonValueKind.Array)
            {
                throw new JsonException("Disk segment 'symbols' property must be a string array.");
            }

            var list = new List<string>(symbolsProp.GetArrayLength());
            foreach (var item in symbolsProp.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.String)
                {
                    throw new JsonException("Disk segment 'symbols' items must all be strings.");
                }

                list.Add(item.GetString()!);
            }

            symbols = list;
        }

        return new DiskSegment(kind, symbols);
    }

    private static bool TryGetPropertyIgnoreCase(JsonElement element, string name, out JsonElement value)
    {
        if (element.TryGetProperty(name, out value))
        {
            return true;
        }

        foreach (var prop in element.EnumerateObject())
        {
            if (string.Equals(prop.Name, name, StringComparison.OrdinalIgnoreCase))
            {
                value = prop.Value;
                return true;
            }
        }

        value = default;
        return false;
    }
}
