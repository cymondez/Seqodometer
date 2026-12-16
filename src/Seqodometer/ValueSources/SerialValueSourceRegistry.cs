namespace Seqodometer;

/// <summary>發號機欄位值來源註冊表（支援靜態代碼集與純委託工廠建立的動態來源，無 DI 容器耦合）。</summary>
public sealed class SerialValueSourceRegistry
{
    private readonly Dictionary<string, Entry> _entries = new(StringComparer.Ordinal);

    /// <summary>註冊靜態代碼集合。</summary>
    /// <param name="name">值來源識別名稱。</param>
    /// <param name="displayName">顯示名稱。</param>
    /// <param name="members">靜態成員清單。</param>
    public void AddCodeSet(
        string name,
        string? displayName,
        params SerialCodeSetMember[] members)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(members);
        if (members.Length == 0)
        {
            throw new ArgumentException("Code set must contain at least one member.", nameof(members));
        }

        var source = new CodeSetValueSource(name, members);
        var options = members
            .Select(static m => new SerialValueOption(m.Key, m.Text, m.DisplayName))
            .ToArray();

        _entries[name] = new Entry(
            new SerialValueSourceInfo(name, displayName, SerialValueSourceKind.CodeSet, IsListable: true, options),
            () => source);
    }

    /// <summary>註冊基於強型別列舉的靜態代碼集合。</summary>
    /// <typeparam name="TEnum">列舉型別。</typeparam>
    /// <param name="name">值來源識別名稱。</param>
    /// <param name="displayName">顯示名稱。</param>
    /// <param name="textSelector">將列舉成員對應至印製代碼字串的函式。</param>
    public void AddCodeSet<TEnum>(
        string name,
        string? displayName,
        Func<TEnum, string> textSelector)
        where TEnum : struct, Enum
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(textSelector);

        var members = Enum.GetValues<TEnum>()
            .Select(e => new SerialCodeSetMember(e.ToString(), textSelector(e), e.ToString()))
            .ToArray();

        var source = new TypedEnumCodeSetValueSource<TEnum>(name, members);
        var options = members
            .Select(static m => new SerialValueOption(m.Key, m.Text, m.DisplayName))
            .ToArray();

        _entries[name] = new Entry(
            new SerialValueSourceInfo(name, displayName, SerialValueSourceKind.CodeSet, IsListable: true, options),
            () => source);
    }

    /// <summary>註冊動態情境值來源工廠。</summary>
    /// <param name="name">值來源識別名稱。</param>
    /// <param name="displayName">顯示名稱。</param>
    /// <param name="factory">每次解析時呼叫之來源實例工廠（純 C# 委派或 DI 解析委派皆可）。</param>
    /// <param name="isListable">該實作是否同時實作 <see cref="IListableContextValueSource"/>。</param>
    public void AddContextValue(
        string name,
        string? displayName,
        Func<IContextValueSource> factory,
        bool isListable = false)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(factory);

        _entries[name] = new Entry(
            new SerialValueSourceInfo(name, displayName, SerialValueSourceKind.ContextValue, isListable, Members: null),
            factory);
    }

    /// <summary>確認指定名稱的來源是否已註冊。</summary>
    public bool Contains(string name) => _entries.ContainsKey(name);

    /// <summary>取得所有已註冊值來源的中繼資料清單。</summary>
    public IReadOnlyList<SerialValueSourceInfo> GetCatalogEntries()
        => [.. _entries.Values.Select(static e => e.Info).OrderBy(static i => i.Name, StringComparer.Ordinal)];

    /// <summary>取得指定值來源的型錄中繼資料。</summary>
    public SerialValueSourceInfo GetRequiredInfo(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        return _entries.TryGetValue(name, out var entry)
            ? entry.Info
            : throw new SerialValueSourceNotFoundException(name);
    }

    /// <summary>建立指定名稱的欄位值來源實例。</summary>
    public IContextValueSource ResolveSource(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        return _entries.TryGetValue(name, out var entry)
            ? entry.Factory()
            : throw new SerialValueSourceNotFoundException(name);
    }

    private sealed record Entry(SerialValueSourceInfo Info, Func<IContextValueSource> Factory);

    private sealed class CodeSetValueSource : IListableContextValueSource
    {
        private readonly string _name;
        private readonly SerialValueOption[] _options;
        private readonly Dictionary<string, SerialValue> _byKey;

        public CodeSetValueSource(string name, IReadOnlyList<SerialCodeSetMember> members)
        {
            _name = name;
            _options = [.. members.Select(static m => new SerialValueOption(m.Key, m.Text, m.DisplayName))];
            _byKey = new Dictionary<string, SerialValue>(StringComparer.OrdinalIgnoreCase);

            foreach (var member in members)
            {
                var value = new SerialValue(member.Key, member.Text);
                _byKey[member.Key] = value;
                _byKey.TryAdd(member.Text, value);
            }
        }

        public Task<SerialValue> ResolveAsync(SerialValueContext context, CancellationToken ct = default)
        {
            ct.ThrowIfCancellationRequested();

            var inputKey = context.GetRequiredInput<string>(_name);
            if (_byKey.TryGetValue(inputKey, out var found))
            {
                return Task.FromResult(found);
            }

            throw new SeqodometerException(
                $"Value '{inputKey}' is not a valid member of code set '{_name}'.");
        }

        public Task<SerialValueListResult> ListAsync(SerialValueQuery query, CancellationToken ct = default)
        {
            ct.ThrowIfCancellationRequested();
            return Task.FromResult(SerialValueInputs.FilterAndPage(_options, query));
        }
    }

    private sealed class TypedEnumCodeSetValueSource<TEnum> : IListableContextValueSource
        where TEnum : struct, Enum
    {
        private readonly string _name;
        private readonly CodeSetValueSource _fallback;

        public TypedEnumCodeSetValueSource(string name, IReadOnlyList<SerialCodeSetMember> members)
        {
            _name = name;
            _fallback = new CodeSetValueSource(name, members);
        }

        public Task<SerialValue> ResolveAsync(SerialValueContext context, CancellationToken ct = default)
        {
            if (context.TryGetInput<TEnum>(out var enumVal, _name))
            {
                var adjusted = context with
                {
                    Inputs = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase)
                    {
                        [_name] = enumVal.ToString(),
                    },
                };
                return _fallback.ResolveAsync(adjusted, ct);
            }

            return _fallback.ResolveAsync(context, ct);
        }

        public Task<SerialValueListResult> ListAsync(SerialValueQuery query, CancellationToken ct = default)
            => _fallback.ListAsync(query, ct);
    }
}
