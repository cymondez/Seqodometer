namespace Seqodometer;

/// <summary>高頻發號機工廠預設實作：依 <c>S → G → C → D</c> 取得生效定義並使用不可變樣板快取。</summary>
public sealed class SerialDispenserFactory : ISerialDispenserFactory
{
    private readonly SerialDefinitionResolver _resolver;
    private readonly SerialTemplateCache _templateCache;
    private readonly ISequenceCounterRepository _counterRepository;
    private readonly ISerialScopeAccessor _scopeAccessor;
    private readonly ISerialClock _clock;
    private readonly SerialValueSourceRegistry _valueSources;
    private readonly IDistributedLock _distributedLock;
    private readonly SeqodometerLockingOptions _lockingOptions;
    private readonly ISerialMessageFormatter _formatter;

    /// <summary>建立 <see cref="SerialDispenserFactory"/> 實例。</summary>
    public SerialDispenserFactory(
        SerialDefinitionResolver resolver,
        SerialTemplateCache templateCache,
        ISequenceCounterRepository counterRepository,
        ISerialScopeAccessor scopeAccessor,
        ISerialClock clock,
        SerialValueSourceRegistry valueSources,
        IDistributedLock distributedLock,
        SeqodometerLockingOptions lockingOptions,
        ISerialMessageFormatter formatter)
    {
        _resolver = resolver ?? throw new ArgumentNullException(nameof(resolver));
        _templateCache = templateCache ?? throw new ArgumentNullException(nameof(templateCache));
        _counterRepository = counterRepository ?? throw new ArgumentNullException(nameof(counterRepository));
        _scopeAccessor = scopeAccessor ?? throw new ArgumentNullException(nameof(scopeAccessor));
        _clock = clock ?? throw new ArgumentNullException(nameof(clock));
        _valueSources = valueSources ?? throw new ArgumentNullException(nameof(valueSources));
        _distributedLock = distributedLock ?? throw new ArgumentNullException(nameof(distributedLock));
        _lockingOptions = lockingOptions ?? throw new ArgumentNullException(nameof(lockingOptions));
        _formatter = formatter ?? throw new ArgumentNullException(nameof(formatter));
    }

    /// <inheritdoc />
    public async Task<ISerialDispenser> GetAsync(string name, CancellationToken ct = default)
        => await FindAsync(name, ct).ConfigureAwait(false)
            ?? throw new SerialDispenserNotFoundException(name);

    /// <inheritdoc />
    public async Task<ISerialDispenser?> FindAsync(string name, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        var scope = _scopeAccessor.CurrentScope;
        var definition = await _resolver.ResolveEffectiveAsync(name, scope, ct).ConfigureAwait(false);
        if (definition is null)
        {
            return null;
        }

        var template = _templateCache.GetOrCompile(definition, scope, _formatter);
        return new SerialDispenser(
            template,
            _counterRepository,
            _scopeAccessor,
            _clock,
            _valueSources,
            _distributedLock,
            _lockingOptions);
    }
}
