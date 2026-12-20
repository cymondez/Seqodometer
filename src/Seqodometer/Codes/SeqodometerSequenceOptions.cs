namespace Seqodometer;

/// <summary>已註冊靜態流水號規則清單之純 POCO 選項。</summary>
public sealed class SeqodometerSequenceOptions
{
    private readonly Dictionary<string, SequenceTemplate> _templates = new(StringComparer.Ordinal);

    /// <summary>註冊或更新一條靜態流水號樣板規則。</summary>
    /// <param name="definition">靜態流水號定義。</param>
    public void AddOrUpdate(SequenceDefinition definition)
    {
        ArgumentNullException.ThrowIfNull(definition);
        _templates[definition.Name] = SequenceTemplate.Compile(definition);
    }

    /// <summary>嘗試依名稱取得已編譯的靜態樣板。</summary>
    /// <param name="name">規則名稱。</param>
    /// <param name="template">編譯樣板實例。</param>
    /// <returns>是否存在此規則。</returns>
    public bool TryGetTemplate(string name, out SequenceTemplate template)
        => _templates.TryGetValue(name, out template!);

    /// <summary>取得所有已註冊規則之唯讀清單。</summary>
    public IReadOnlyCollection<SequenceTemplate> Templates => _templates.Values;
}
