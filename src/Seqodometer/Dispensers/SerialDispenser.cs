namespace Seqodometer;

/// <summary>發號機高頻取號預設實作（協調單次時鐘快照、鎖守衛、原子計數與本地雙射渲染）。</summary>
public sealed class SerialDispenser : ISerialDispenser
{
    private readonly SerialTemplate _template;
    private readonly ISequenceCounterRepository _counterRepository;
    private readonly ISerialScopeAccessor _scopeAccessor;
    private readonly ISerialClock _clock;
    private readonly SerialValueSourceRegistry _valueSources;
    private readonly IDistributedLock _distributedLock;
    private readonly SeqodometerLockingOptions _lockingOptions;
    private readonly string[] _distinctFieldSources;

    internal SerialDispenser(
        SerialTemplate template,
        ISequenceCounterRepository counterRepository,
        ISerialScopeAccessor scopeAccessor,
        ISerialClock clock,
        SerialValueSourceRegistry valueSources,
        IDistributedLock distributedLock,
        SeqodometerLockingOptions lockingOptions)
    {
        _template = template ?? throw new ArgumentNullException(nameof(template));
        _counterRepository = counterRepository ?? throw new ArgumentNullException(nameof(counterRepository));
        _scopeAccessor = scopeAccessor ?? throw new ArgumentNullException(nameof(scopeAccessor));
        _clock = clock ?? throw new ArgumentNullException(nameof(clock));
        _valueSources = valueSources ?? throw new ArgumentNullException(nameof(valueSources));
        _distributedLock = distributedLock ?? throw new ArgumentNullException(nameof(distributedLock));
        _lockingOptions = lockingOptions ?? throw new ArgumentNullException(nameof(lockingOptions));
        _distinctFieldSources =
        [
            .. template.Definition.Segments
                .OfType<FieldSegment>()
                .Select(static f => f.Source)
                .Distinct(StringComparer.Ordinal),
        ];
    }

    /// <inheritdoc />
    public string Name => _template.Name;

    /// <summary>此發號機持有的已編譯不可變樣板。</summary>
    public SerialTemplate Template => _template;

    /// <inheritdoc />
    public async Task<string> NextAsync(
        IReadOnlyDictionary<string, object?>? inputs = null,
        CancellationToken ct = default)
    {
        var now = await _clock.GetNowAsync(ct).ConfigureAwait(false);
        var scope = _scopeAccessor.CurrentScope;
        var normalizedInputs = SerialValueInputs.Normalize(inputs);

        var resolvedFields = new Dictionary<string, SerialValue>(_distinctFieldSources.Length, StringComparer.Ordinal);
        foreach (var sourceName in _distinctFieldSources)
        {
            var source = _valueSources.ResolveSource(sourceName);
            var ctx = new SerialValueContext(_template.Name, sourceName, normalizedInputs, scope, now);
            var value = await source.ResolveAsync(ctx, ct).ConfigureAwait(false);
            resolvedFields[sourceName] = value;
        }

        var counterName = _template.CounterName(resolvedFields);
        var period = _template.PeriodOf(now);
        var key = new SequenceCounterKey(counterName, period, scope);

        long? ordinal;
        if (_counterRepository.IsNativelyAtomic)
        {
            ordinal = await _counterRepository.TryNextAsync(key, _template.RemainingCapacity, ct).ConfigureAwait(false);
        }
        else
        {
            var lockKey = DistributedLockGuard.CounterLockKey(_lockingOptions, key);
            await using var handle = await DistributedLockGuard.AcquireOrThrowAsync(
                _distributedLock, lockKey, _lockingOptions.AcquireTimeout, ct).ConfigureAwait(false);
            ordinal = await _counterRepository.TryNextAsync(key, _template.RemainingCapacity, ct).ConfigureAwait(false);
        }

        if (ordinal is null)
        {
            throw new SerialExhaustedException(_template.Name, period);
        }

        var offset = _template.StartOffset + ordinal.Value - 1;
        return _template.Render(now, resolvedFields, offset);
    }
}
