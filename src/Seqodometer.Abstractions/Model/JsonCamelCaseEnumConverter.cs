using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Seqodometer;

/// <summary>
/// 強制於任意 <see cref="JsonSerializerOptions"/> 下皆將列舉以 camelCase 字串讀寫的 JSON 轉換器，
/// 且於反序列化時拒絕數值形式與未定義成員名稱。
/// </summary>
/// <typeparam name="TEnum">目標列舉型別。</typeparam>
public sealed class JsonCamelCaseEnumConverter<TEnum> : JsonConverter<TEnum>
    where TEnum : struct, Enum
{
    /// <inheritdoc />
    public override TEnum Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType != JsonTokenType.String)
        {
            throw new JsonException($"Expected string token for enum {typeof(TEnum).Name}, got {reader.TokenType}.");
        }

        var raw = reader.GetString();
        if (string.IsNullOrWhiteSpace(raw) || int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out _))
        {
            throw new JsonException($"Invalid string value '{raw}' for enum {typeof(TEnum).Name}.");
        }

        if (Enum.TryParse<TEnum>(raw, ignoreCase: true, out var value) && Enum.IsDefined(value))
        {
            return value;
        }

        throw new JsonException($"Unknown enum value '{raw}' for {typeof(TEnum).Name}.");
    }

    /// <inheritdoc />
    public override void Write(Utf8JsonWriter writer, TEnum value, JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteStringValue(JsonNamingPolicy.CamelCase.ConvertName(value.ToString()));
    }
}
