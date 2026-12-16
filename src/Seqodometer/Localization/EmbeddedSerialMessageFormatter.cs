using System.Globalization;
using System.Reflection;
using System.Text.Json;

namespace Seqodometer;

/// <summary>內建雙語（<c>en</c> 與 <c>zh-Hant</c>）驗證訊息格式化器，讀取組件內嵌 JSON 資源。</summary>
public sealed class EmbeddedSerialMessageFormatter : ISerialMessageFormatter
{
    private static readonly IReadOnlyDictionary<string, string> English = Load("Seqodometer.Localization.Resources.en.json");
    private static readonly IReadOnlyDictionary<string, string> TraditionalChinese = Load("Seqodometer.Localization.Resources.zh-Hant.json");

    private readonly CultureInfo? _fixedCulture;

    /// <summary>建立會依執行緒目前 UI 文化特性自動選擇語系的格式化器。</summary>
    public EmbeddedSerialMessageFormatter() : this(null) { }

    /// <summary>建立固定使用指定文化特性的格式化器（適合測試或後端指定語系）。</summary>
    /// <param name="culture">目標文化特性；為 <c>null</c> 時於每次呼叫依 <see cref="CultureInfo.CurrentUICulture"/> 決定。</param>
    public EmbeddedSerialMessageFormatter(CultureInfo? culture)
    {
        _fixedCulture = culture;
    }

    /// <inheritdoc />
    public string Format(SerialValidationError error)
    {
        ArgumentNullException.ThrowIfNull(error);

        var culture = _fixedCulture ?? CultureInfo.CurrentUICulture;
        var table = IsTraditionalChinese(culture) ? TraditionalChinese : English;

        if (!table.TryGetValue(error.Code, out var template) && !English.TryGetValue(error.Code, out template))
        {
            return error.Code;
        }

        if (error.Arguments is null || error.Arguments.Count == 0)
        {
            return template;
        }

        var args = new object?[error.Arguments.Count];
        for (var i = 0; i < args.Length; i++)
        {
            args[i] = error.Arguments[i];
        }

        return string.Format(culture, template, args);
    }

    private static bool IsTraditionalChinese(CultureInfo culture)
    {
        for (var c = culture; c is not null && !string.IsNullOrEmpty(c.Name); c = c.Parent)
        {
            if (c.Name.Equals("zh-Hant", StringComparison.OrdinalIgnoreCase)
                || c.Name.Equals("zh-TW", StringComparison.OrdinalIgnoreCase)
                || c.Name.Equals("zh-HK", StringComparison.OrdinalIgnoreCase)
                || c.Name.Equals("zh-MO", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    private static IReadOnlyDictionary<string, string> Load(string resourceName)
    {
        var assembly = typeof(EmbeddedSerialMessageFormatter).GetTypeInfo().Assembly;
        using var stream = assembly.GetManifestResourceStream(resourceName)
            ?? throw new InvalidOperationException($"Embedded localization resource '{resourceName}' was not found.");

        return JsonSerializer.Deserialize<Dictionary<string, string>>(stream)
            ?? new Dictionary<string, string>(StringComparer.Ordinal);
    }
}
