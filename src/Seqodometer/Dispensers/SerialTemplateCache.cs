using System.Collections.Concurrent;

namespace Seqodometer;

/// <summary>執行緒安全的不可變 <see cref="SerialTemplate"/> 編譯快取。</summary>
public sealed class SerialTemplateCache
{
    private readonly ConcurrentDictionary<CacheKey, Entry> _entries = new();

    /// <summary>取得或編譯對應定義之不可變樣板；僅於定義內容實質變更時重新編譯。</summary>
    /// <param name="definition">生效的發號機定義。</param>
    /// <param name="scope">所屬隔離範疇。</param>
    /// <param name="formatter">驗證失敗時使用的訊息格式化器。</param>
    /// <returns>不可變樣板實例。</returns>
    public SerialTemplate GetOrCompile(
        SerialDefinition definition,
        string? scope = null,
        ISerialMessageFormatter? formatter = null)
    {
        ArgumentNullException.ThrowIfNull(definition);

        var key = new CacheKey(scope, definition.Name);
        if (_entries.TryGetValue(key, out var existing) && AreEquivalent(existing.Definition, definition))
        {
            return existing.Template;
        }

        var compiled = SerialTemplate.Compile(definition, formatter);
        var snapshot = CloneSnapshot(definition);
        _entries[key] = new Entry(snapshot, compiled);
        return compiled;
    }

    /// <summary>移除指定範疇與名稱的樣板快取。</summary>
    public void Invalidate(string name, string? scope = null)
        => _entries.TryRemove(new CacheKey(scope, name), out _);

    private static SerialDefinition CloneSnapshot(SerialDefinition source)
        => source with
        {
            Segments = [.. source.Segments.Select(CloneSegment)],
        };

    private static SerialSegment CloneSegment(SerialSegment seg) => seg switch
    {
        DiskSegment { Kind: DiskKind.Custom, Symbols: { } s } d => d with { Symbols = [.. s] },
        _ => seg,
    };

    private static bool AreEquivalent(SerialDefinition a, SerialDefinition b)
    {
        if (ReferenceEquals(a, b))
        {
            return true;
        }

        if (!string.Equals(a.Name, b.Name, StringComparison.Ordinal)
            || !string.Equals(a.DisplayName, b.DisplayName, StringComparison.Ordinal)
            || a.Period != b.Period
            || !string.Equals(a.Start, b.Start, StringComparison.Ordinal))
        {
            return false;
        }

        var segA = a.Segments ?? [];
        var segB = b.Segments ?? [];
        if (segA.Count != segB.Count)
        {
            return false;
        }

        for (var i = 0; i < segA.Count; i++)
        {
            if (!SegmentsEqual(segA[i], segB[i]))
            {
                return false;
            }
        }

        return true;
    }

    private static bool SegmentsEqual(SerialSegment x, SerialSegment y)
    {
        if (x is DiskSegment dx && y is DiskSegment dy)
        {
            if (dx.Kind != dy.Kind)
            {
                return false;
            }

            if (dx.Symbols is null && dy.Symbols is null)
            {
                return true;
            }

            if (dx.Symbols is null || dy.Symbols is null)
            {
                return false;
            }

            return dx.Symbols.SequenceEqual(dy.Symbols, StringComparer.Ordinal);
        }

        return Equals(x, y);
    }

    private readonly record struct CacheKey(string? Scope, string Name);
    private sealed record Entry(SerialDefinition Definition, SerialTemplate Template);
}
