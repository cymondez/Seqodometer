namespace Seqodometer;

/// <summary>純 C# 無容器啟動器 <see cref="SeqodometerRuntime"/> 的組態選項。</summary>
public sealed class SeqodometerRuntimeOptions
{
    private readonly Dictionary<string, SerialDefinition> _codeDefaults = new(StringComparer.Ordinal);

    internal SeqodometerSequenceOptions SequenceOptions { get; } = new();
    internal SerialValueSourceRegistry ValueSourceRegistry { get; } = new();
    internal SeqodometerLockingOptions LockingOptions { get; } = new();
    internal IReadOnlyDictionary<string, SerialDefinition> CodeDefaults => _codeDefaults;

    internal ISequenceCounterRepository? CounterRepository { get; private set; }
    internal ISerialDefinitionRepository? DefinitionRepository { get; private set; }
    internal ISerialDefinitionSource DefinitionSource { get; private set; } = EmptySerialDefinitionSource.Instance;
    internal IDistributedLock? DistributedLock { get; private set; }
    internal ISerialClock? Clock { get; private set; }
    internal ISerialScopeAccessor? ScopeAccessor { get; private set; }
    internal ISerialMessageFormatter? MessageFormatter { get; private set; }
    internal TimeSpan? DefinitionCacheTtl { get; private set; }
    internal TimeProvider DefinitionCacheTimeProvider { get; private set; } = TimeProvider.System;

    /// <summary>註冊宣告式靜態樣板流水號規則。</summary>
    public SeqodometerRuntimeOptions ConfigureSequence(
        string name,
        string template,
        SequenceOverflow overflow = SequenceOverflow.Widen)
    {
        SequenceOptions.AddOrUpdate(new SequenceDefinition(name, template, overflow));
        return this;
    }

    /// <summary>註冊宣告式靜態樣板流水號規則（等同 <see cref="ConfigureSequence"/>）。</summary>
    public SeqodometerRuntimeOptions DefineSequence(
        string name,
        string template,
        SequenceOverflow overflow = SequenceOverflow.Widen)
        => ConfigureSequence(name, template, overflow);

    /// <summary>註冊程式碼層級（D 層）發號機預設定義。</summary>
    public SeqodometerRuntimeOptions DefineDispenser(SerialDefinition definition)
    {
        ArgumentNullException.ThrowIfNull(definition);
        ArgumentException.ThrowIfNullOrWhiteSpace(definition.Name);
        _codeDefaults[definition.Name] = definition;
        return this;
    }

    /// <summary>註冊靜態代碼集合。</summary>
    public SeqodometerRuntimeOptions AddCodeSet(
        string name,
        string? displayName,
        params SerialCodeSetMember[] members)
    {
        ValueSourceRegistry.AddCodeSet(name, displayName, members);
        return this;
    }

    /// <summary>註冊基於列舉的靜態代碼集合。</summary>
    public SeqodometerRuntimeOptions AddCodeSet<TEnum>(
        string name,
        string? displayName,
        Func<TEnum, string> textSelector)
        where TEnum : struct, Enum
    {
        ValueSourceRegistry.AddCodeSet(name, displayName, textSelector);
        return this;
    }

    /// <summary>透過純委派工廠註冊動態情境值來源。</summary>
    public SeqodometerRuntimeOptions AddContextValue(
        string name,
        string? displayName,
        Func<IContextValueSource> factory,
        bool isListable = false)
    {
        ValueSourceRegistry.AddContextValue(name, displayName, factory, isListable);
        return this;
    }

    /// <summary>同時設定純記憶體計數器與發號機定義倉儲。</summary>
    public SeqodometerRuntimeOptions UseInMemoryStores()
    {
        CounterRepository = new InMemorySequenceCounterRepository();
        DefinitionRepository = new InMemorySerialDefinitionRepository();
        return this;
    }

    /// <summary>指定自訂計數器倉儲實作。</summary>
    public SeqodometerRuntimeOptions UseCounterRepository(ISequenceCounterRepository repository)
    {
        CounterRepository = repository ?? throw new ArgumentNullException(nameof(repository));
        return this;
    }

    /// <summary>指定自訂發號機定義倉儲實作。</summary>
    public SeqodometerRuntimeOptions UseDefinitionRepository(ISerialDefinitionRepository repository)
    {
        DefinitionRepository = repository ?? throw new ArgumentNullException(nameof(repository));
        return this;
    }

    /// <summary>指定唯讀 C 層外部／組態定義來源。</summary>
    public SeqodometerRuntimeOptions UseDefinitionSource(ISerialDefinitionSource source)
    {
        DefinitionSource = source ?? throw new ArgumentNullException(nameof(source));
        return this;
    }

    /// <summary>為定義倉儲啟用純 BCL 記憶體快取裝飾器。</summary>
    public SeqodometerRuntimeOptions UseDefinitionCache(TimeSpan ttl, TimeProvider? timeProvider = null)
    {
        if (ttl <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(ttl), ttl, "Cache TTL must be positive.");
        }

        DefinitionCacheTtl = ttl;
        DefinitionCacheTimeProvider = timeProvider ?? TimeProvider.System;
        return this;
    }

    /// <summary>抽換跨實例分散式鎖實作並可選配鎖定選項。</summary>
    public SeqodometerRuntimeOptions UseDistributedLock(
        IDistributedLock distributedLock,
        Action<SeqodometerLockingOptions>? configure = null)
    {
        DistributedLock = distributedLock ?? throw new ArgumentNullException(nameof(distributedLock));
        configure?.Invoke(LockingOptions);
        return this;
    }

    /// <summary>設定鎖定行為選項（鍵前綴、取得逾時、<see cref="SeqodometerLockingOptions.RequireDistributedLock"/>）。</summary>
    public SeqodometerRuntimeOptions ConfigureLocking(Action<SeqodometerLockingOptions> configure)
    {
        ArgumentNullException.ThrowIfNull(configure);
        configure(LockingOptions);
        return this;
    }

    /// <summary>指定自訂時鐘實作。</summary>
    public SeqodometerRuntimeOptions UseClock(ISerialClock clock)
    {
        Clock = clock ?? throw new ArgumentNullException(nameof(clock));
        return this;
    }

    /// <summary>指定自訂隔離範疇存取器。</summary>
    public SeqodometerRuntimeOptions UseScopeAccessor(ISerialScopeAccessor scopeAccessor)
    {
        ScopeAccessor = scopeAccessor ?? throw new ArgumentNullException(nameof(scopeAccessor));
        return this;
    }

    /// <summary>指定自訂驗證訊息格式化器。</summary>
    public SeqodometerRuntimeOptions UseMessageFormatter(ISerialMessageFormatter formatter)
    {
        MessageFormatter = formatter ?? throw new ArgumentNullException(nameof(formatter));
        return this;
    }
}
