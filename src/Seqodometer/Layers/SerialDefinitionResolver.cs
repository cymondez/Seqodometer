namespace Seqodometer;

/// <summary>
/// 四階整棵取代定義解析器（<c>S → G → C → D</c>）：
/// 較高優先層級只要存在同名定義即整棵覆蓋下層，絕不跨層合併部分片段。
/// </summary>
public sealed class SerialDefinitionResolver
{
    private readonly ISerialDefinitionRepository _definitions;
    private readonly ISerialDefinitionSource _source;
    private readonly IReadOnlyDictionary<string, SerialDefinition> _codeDefaults;

    /// <summary>建立四階定義解析器實例。</summary>
    /// <param name="definitions">負責 S 與 G 層持久化的定義倉儲。</param>
    /// <param name="source">負責 C 層外部／組態來源的唯讀埠（選填）。</param>
    /// <param name="codeDefaults">負責 D 層程式碼預設定義之唯讀字典（選填）。</param>
    public SerialDefinitionResolver(
        ISerialDefinitionRepository definitions,
        ISerialDefinitionSource? source = null,
        IReadOnlyDictionary<string, SerialDefinition>? codeDefaults = null)
    {
        _definitions = definitions ?? throw new ArgumentNullException(nameof(definitions));
        _source = source ?? EmptySerialDefinitionSource.Instance;
        _codeDefaults = codeDefaults ?? new Dictionary<string, SerialDefinition>(StringComparer.Ordinal);
    }

    /// <summary>解析指定範疇下的最終生效定義。</summary>
    /// <param name="name">發號機名稱。</param>
    /// <param name="scope">目標隔離範疇；為 <c>null</c> 時從 G 層起查。</param>
    /// <param name="ct">取消權杖。</param>
    /// <returns>最高優先層級的完整定義；所有階層均未定義則回傳 <c>null</c>。</returns>
    public async Task<SerialDefinition?> ResolveEffectiveAsync(
        string name,
        string? scope,
        CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        if (scope is not null)
        {
            var scoped = await _definitions.FindAsync(name, scope, ct).ConfigureAwait(false);
            if (scoped is not null)
            {
                return scoped;
            }
        }

        var global = await _definitions.FindAsync(name, null, ct).ConfigureAwait(false);
        if (global is not null)
        {
            return global;
        }

        var fromSource = await _source.FindAsync(name, ct).ConfigureAwait(false);
        if (fromSource is not null)
        {
            return fromSource;
        }

        return _codeDefaults.TryGetValue(name, out var codeDefault) ? codeDefault : null;
    }

    /// <summary>取得單一發號機的生效定義與來源狀態（<c>Own</c>／<c>Inherited</c>／<c>Overridden</c>）。</summary>
    public async Task<SerialDispenserInfo?> ResolveInfoAsync(
        string name,
        string? scope,
        CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        var scoped = scope is not null
            ? await _definitions.FindAsync(name, scope, ct).ConfigureAwait(false)
            : null;
        var global = await _definitions.FindAsync(name, null, ct).ConfigureAwait(false);
        var sourceDef = await _source.FindAsync(name, ct).ConfigureAwait(false);
        _codeDefaults.TryGetValue(name, out var codeDef);

        return BuildInfo(scope, scoped, global, sourceDef, codeDef);
    }

    /// <summary>列出指定範疇下的所有有效發號機定義及其階層來源狀態。</summary>
    public async Task<IReadOnlyList<SerialDispenserInfo>> ListInfoAsync(
        string? scope,
        CancellationToken ct = default)
    {
        var scopedList = scope is not null
            ? await _definitions.GetListAsync(scope, ct).ConfigureAwait(false)
            : [];
        var globalList = await _definitions.GetListAsync(null, ct).ConfigureAwait(false);
        var sourceList = await _source.GetListAsync(ct).ConfigureAwait(false);

        var scopedMap = scopedList.ToDictionary(static d => d.Name, StringComparer.Ordinal);
        var globalMap = globalList.ToDictionary(static d => d.Name, StringComparer.Ordinal);
        var sourceMap = sourceList.ToDictionary(static d => d.Name, StringComparer.Ordinal);

        var allNames = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var k in scopedMap.Keys) allNames.Add(k);
        foreach (var k in globalMap.Keys) allNames.Add(k);
        foreach (var k in sourceMap.Keys) allNames.Add(k);
        foreach (var k in _codeDefaults.Keys) allNames.Add(k);

        var results = new List<SerialDispenserInfo>(allNames.Count);
        foreach (var name in allNames)
        {
            scopedMap.TryGetValue(name, out var scoped);
            globalMap.TryGetValue(name, out var global);
            sourceMap.TryGetValue(name, out var sourceDef);
            _codeDefaults.TryGetValue(name, out var codeDef);

            var info = BuildInfo(scope, scoped, global, sourceDef, codeDef);
            if (info is not null)
            {
                results.Add(info);
            }
        }

        return results;
    }

    /// <summary>判斷除目前寫入目標層外，較低層級是否已有同名定義（供判斷 <see cref="SerialDeleteOutcome"/>）。</summary>
    public async Task<bool> HasLowerTierDefinitionAsync(
        string name,
        string? scope,
        CancellationToken ct = default)
    {
        if (scope is not null)
        {
            if (await _definitions.FindAsync(name, null, ct).ConfigureAwait(false) is not null)
            {
                return true;
            }
        }

        if (await _source.FindAsync(name, ct).ConfigureAwait(false) is not null)
        {
            return true;
        }

        return _codeDefaults.ContainsKey(name);
    }

    private static SerialDispenserInfo? BuildInfo(
        string? scope,
        SerialDefinition? scoped,
        SerialDefinition? global,
        SerialDefinition? sourceDef,
        SerialDefinition? codeDef)
    {
        if (scope is not null)
        {
            if (scoped is not null)
            {
                var hasLower = global is not null || sourceDef is not null || codeDef is not null;
                return new SerialDispenserInfo(
                    scoped,
                    hasLower ? SerialDispenserOrigin.Overridden : SerialDispenserOrigin.Own);
            }

            var inherited = global ?? sourceDef ?? codeDef;
            return inherited is null
                ? null
                : new SerialDispenserInfo(inherited, SerialDispenserOrigin.Inherited);
        }

        if (global is not null)
        {
            var hasLower = sourceDef is not null || codeDef is not null;
            return new SerialDispenserInfo(
                global,
                hasLower ? SerialDispenserOrigin.Overridden : SerialDispenserOrigin.Own);
        }

        var fallback = sourceDef ?? codeDef;
        return fallback is null
            ? null
            : new SerialDispenserInfo(fallback, SerialDispenserOrigin.Inherited);
    }
}
