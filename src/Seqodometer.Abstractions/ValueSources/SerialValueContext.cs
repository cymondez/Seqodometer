using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text.Json;

namespace Seqodometer;

/// <summary>取號當下傳入值來源的純上下文物件（不暴露服務容器）。</summary>
/// <param name="DispenserName">目前取號中的發號機名稱。</param>
/// <param name="Source">目前正在解析的值來源名稱。</param>
/// <param name="Inputs">呼叫端於當次取號傳入的輸入參數字典。</param>
/// <param name="Scope">當次取號的隔離範疇（全域／單體為 <c>null</c>）。</param>
/// <param name="Now">當次取號使用的單次時鐘快照。</param>
public sealed record SerialValueContext(
    string DispenserName,
    string Source,
    IReadOnlyDictionary<string, object?> Inputs,
    string? Scope,
    DateTimeOffset Now)
{
    /// <summary>嘗試讀取並轉換指定輸入參數。</summary>
    /// <typeparam name="T">預期輸入型別。</typeparam>
    /// <param name="value">轉換成功後的參數值。</param>
    /// <param name="name">參數鍵名；省略時預設使用 <see cref="Source"/>。</param>
    /// <returns>存在且型別相容時回傳 <c>true</c>，否則回傳 <c>false</c>。</returns>
    public bool TryGetInput<T>([MaybeNullWhen(false)] out T value, string? name = null)
    {
        var key = string.IsNullOrWhiteSpace(name) ? Source : name;
        if (!TryFindRawInput(key, out var raw) || raw is null)
        {
            value = default;
            return false;
        }

        if (raw is T direct)
        {
            value = direct;
            return true;
        }

        var targetType = typeof(T);
        var underlying = Nullable.GetUnderlyingType(targetType) ?? targetType;

        if (raw is JsonElement element)
        {
            if (element.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined)
            {
                value = default;
                return false;
            }

            try
            {
                var deserialized = element.Deserialize<T>(SerialJson.Options);
                if (deserialized is not null)
                {
                    value = deserialized;
                    return true;
                }
            }
            catch (JsonException)
            {
                value = default;
                return false;
            }
        }

        if (underlying.IsEnum && raw is string enumText && Enum.TryParse(underlying, enumText, ignoreCase: true, out var parsedEnum))
        {
            value = (T)parsedEnum;
            return true;
        }

        if (underlying == typeof(Guid) && raw is string guidText && Guid.TryParse(guidText, out var parsedGuid))
        {
            value = (T)(object)parsedGuid;
            return true;
        }

        if (underlying == typeof(string))
        {
            var str = Convert.ToString(raw, CultureInfo.InvariantCulture);
            if (str is not null)
            {
                value = (T)(object)str;
                return true;
            }
        }

        try
        {
            if (raw is IConvertible)
            {
                var converted = Convert.ChangeType(raw, underlying, CultureInfo.InvariantCulture);
                if (converted is not null)
                {
                    value = (T)converted;
                    return true;
                }
            }
        }
        catch (Exception ex) when (ex is InvalidCastException or FormatException or OverflowException)
        {
            value = default;
            return false;
        }

        value = default;
        return false;
    }

    /// <summary>取得必要輸入參數，若遺失或無法轉型為 <typeparamref name="T"/> 則拋出例外。</summary>
    /// <typeparam name="T">預期輸入型別。</typeparam>
    /// <param name="name">參數鍵名；省略時預設使用 <see cref="Source"/>。</param>
    /// <returns>轉換後的參數值。</returns>
    /// <exception cref="SeqodometerException">當參數未提供或型別不相容時拋出。</exception>
    public T GetRequiredInput<T>(string? name = null)
    {
        var key = string.IsNullOrWhiteSpace(name) ? Source : name;
        if (TryGetInput<T>(out var value, key))
        {
            return value;
        }

        throw new SeqodometerException(
            $"Input '{key}' is required as {typeof(T).Name} for value source '{Source}' on dispenser '{DispenserName}'.");
    }

    private bool TryFindRawInput(string key, out object? raw)
    {
        if (Inputs.TryGetValue(key, out raw))
        {
            return true;
        }

        foreach (var pair in Inputs)
        {
            if (string.Equals(pair.Key, key, StringComparison.OrdinalIgnoreCase))
            {
                raw = pair.Value;
                return true;
            }
        }

        raw = null;
        return false;
    }
}
