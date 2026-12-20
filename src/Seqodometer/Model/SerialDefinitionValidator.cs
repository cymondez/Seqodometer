namespace Seqodometer;

/// <summary>純函式發號機定義驗證器：一次性收集全部結構與欄位來源錯誤並回傳。</summary>
public static class SerialDefinitionValidator
{
    /// <summary>驗證發號機定義，並可選擇比對已註冊的欄位值來源名稱集合。</summary>
    /// <param name="definition">待驗證的發號機定義。</param>
    /// <param name="knownSources">選填的已註冊值來源檢查委派（傳回 <c>true</c> 表示來源存在）。</param>
    /// <returns>結構化驗證錯誤清單；空清單代表完全有效。</returns>
    public static IReadOnlyList<SerialValidationError> Validate(
        SerialDefinition definition,
        Func<string, bool>? knownSources = null)
    {
        ArgumentNullException.ThrowIfNull(definition);

        var (template, errors) = SerialTemplate.TryCompileInternal(definition);
        if (knownSources is null)
        {
            return errors;
        }

        var combined = new List<SerialValidationError>(errors);
        if (definition.Segments is not null)
        {
            foreach (var field in definition.Segments.OfType<FieldSegment>())
            {
                if (!string.IsNullOrWhiteSpace(field.Source) && !knownSources(field.Source))
                {
                    combined.Add(new SerialValidationError("segment.field.source_unknown", [field.Source]));
                }
            }
        }

        _ = template;
        return combined;
    }
}
