namespace Seqodometer;

/// <summary>發號機後台管理、型錄查詢、驗證與預覽門面預設實作。</summary>
public sealed class SerialDispenserManager : ISerialDispenserManager
{
    private static readonly IReadOnlyList<SerialDiskOption> StandardDisks =
    [
        new(DiskKind.Digit, ["0", "1", "2", "3", "4", "5", "6", "7", "8", "9"]),
        new(DiskKind.Alpha, ["A", "B", "C", "D", "E", "F", "G", "H", "I", "J", "K", "L", "M", "N", "O", "P", "Q", "R", "S", "T", "U", "V", "W", "X", "Y", "Z"]),
        new(DiskKind.Custom, null),
    ];

    private static readonly IReadOnlyList<SequencePeriod> SupportedPeriods =
        Enum.GetValues<SequencePeriod>();

    private readonly SerialDefinitionResolver _resolver;
    private readonly ISerialDefinitionRepository _definitions;
    private readonly SerialTemplateCache _templateCache;
    private readonly ISerialScopeAccessor _scopeAccessor;
    private readonly ISerialClock _clock;
    private readonly SerialValueSourceRegistry _valueSources;
    private readonly IDistributedLock _distributedLock;
    private readonly SeqodometerLockingOptions _lockingOptions;
    private readonly ISerialMessageFormatter _formatter;

    /// <summary>建立 <see cref="SerialDispenserManager"/> 實例。</summary>
    public SerialDispenserManager(
        SerialDefinitionResolver resolver,
        ISerialDefinitionRepository definitions,
        SerialTemplateCache templateCache,
        ISerialScopeAccessor scopeAccessor,
        ISerialClock clock,
        SerialValueSourceRegistry valueSources,
        IDistributedLock distributedLock,
        SeqodometerLockingOptions lockingOptions,
        ISerialMessageFormatter formatter)
    {
        _resolver = resolver ?? throw new ArgumentNullException(nameof(resolver));
        _definitions = definitions ?? throw new ArgumentNullException(nameof(definitions));
        _templateCache = templateCache ?? throw new ArgumentNullException(nameof(templateCache));
        _scopeAccessor = scopeAccessor ?? throw new ArgumentNullException(nameof(scopeAccessor));
        _clock = clock ?? throw new ArgumentNullException(nameof(clock));
        _valueSources = valueSources ?? throw new ArgumentNullException(nameof(valueSources));
        _distributedLock = distributedLock ?? throw new ArgumentNullException(nameof(distributedLock));
        _lockingOptions = lockingOptions ?? throw new ArgumentNullException(nameof(lockingOptions));
        _formatter = formatter ?? throw new ArgumentNullException(nameof(formatter));
    }

    /// <inheritdoc />
    public Task<SerialCatalog> GetCatalogAsync(CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        var catalog = new SerialCatalog(StandardDisks, _valueSources.GetCatalogEntries(), SupportedPeriods);
        return Task.FromResult(catalog);
    }

    /// <inheritdoc />
    public async Task<SerialValueListResult> ListValuesAsync(
        string source,
        SerialValueQuery query,
        CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(source);
        ArgumentNullException.ThrowIfNull(query);

        var info = _valueSources.GetRequiredInfo(source);
        if (!info.IsListable)
        {
            var resolved = _valueSources.ResolveSource(source);
            if (resolved is IListableContextValueSource dynamicListable)
            {
                return await dynamicListable.ListAsync(query, ct).ConfigureAwait(false);
            }

            throw new SeqodometerException($"Serial value source '{source}' does not support listing candidate values.");
        }

        var instance = _valueSources.ResolveSource(source);
        if (instance is IListableContextValueSource listable)
        {
            return await listable.ListAsync(query, ct).ConfigureAwait(false);
        }

        throw new SeqodometerException($"Serial value source '{source}' does not implement {nameof(IListableContextValueSource)}.");
    }

    /// <inheritdoc />
    public async Task<SerialValidationResult> ValidateAsync(
        SerialDefinition definition,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(definition);

        var errors = SerialDefinitionValidator.Validate(definition, _valueSources.Contains);
        var messages = errors.Select(_formatter.Format).ToArray();
        if (errors.Count > 0)
        {
            return new SerialValidationResult(errors, messages, Capacity: null, Samples: []);
        }

        var template = SerialTemplate.Compile(definition, _formatter);
        var now = await _clock.GetNowAsync(ct).ConfigureAwait(false);
        var previewFields = await BuildPreviewFieldsAsync(definition, ct).ConfigureAwait(false);

        var sampleCount = (int)Math.Min(3, template.RemainingCapacity);
        var samples = new string[sampleCount];
        for (var i = 0; i < sampleCount; i++)
        {
            samples[i] = template.Render(now, previewFields, template.StartOffset + i);
        }

        return new SerialValidationResult(errors, messages, template.Capacity, samples);
    }

    /// <inheritdoc />
    public async Task SaveAsync(SerialDefinition definition, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(definition);

        var errors = SerialDefinitionValidator.Validate(definition, _valueSources.Contains);
        if (errors.Count > 0)
        {
            var messages = errors.Select(_formatter.Format).ToArray();
            throw new SerialValidationException(errors, messages);
        }

        var scope = _scopeAccessor.CurrentScope;
        var lockKey = DistributedLockGuard.DefinitionLockKey(_lockingOptions, definition.Name, scope);
        await using var handle = await DistributedLockGuard.AcquireOrThrowAsync(
            _distributedLock, lockKey, _lockingOptions.AcquireTimeout, ct).ConfigureAwait(false);

        await _definitions.SaveAsync(definition, scope, ct).ConfigureAwait(false);
        _templateCache.Invalidate(definition.Name, scope);
    }

    /// <inheritdoc />
    public async Task<SerialDeleteOutcome> DeleteAsync(string name, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        var scope = _scopeAccessor.CurrentScope;
        var lockKey = DistributedLockGuard.DefinitionLockKey(_lockingOptions, name, scope);
        await using var handle = await DistributedLockGuard.AcquireOrThrowAsync(
            _distributedLock, lockKey, _lockingOptions.AcquireTimeout, ct).ConfigureAwait(false);

        var deleted = await _definitions.DeleteAsync(name, scope, ct).ConfigureAwait(false);
        _templateCache.Invalidate(name, scope);

        var hasLower = await _resolver.HasLowerTierDefinitionAsync(name, scope, ct).ConfigureAwait(false);
        return deleted
            ? (hasLower ? SerialDeleteOutcome.RevertedToInherited : SerialDeleteOutcome.Deleted)
            : (hasLower ? SerialDeleteOutcome.Inherited : SerialDeleteOutcome.NotFound);
    }

    /// <inheritdoc />
    public Task<IReadOnlyList<SerialDispenserInfo>> ListAsync(CancellationToken ct = default)
        => _resolver.ListInfoAsync(_scopeAccessor.CurrentScope, ct);

    /// <inheritdoc />
    public Task<SerialDispenserInfo?> GetAsync(string name, CancellationToken ct = default)
        => _resolver.ResolveInfoAsync(name, _scopeAccessor.CurrentScope, ct);

    private async Task<IReadOnlyDictionary<string, SerialValue>> BuildPreviewFieldsAsync(
        SerialDefinition definition,
        CancellationToken ct)
    {
        var result = new Dictionary<string, SerialValue>(StringComparer.Ordinal);
        if (definition.Segments is null)
        {
            return result;
        }

        foreach (var field in definition.Segments.OfType<FieldSegment>())
        {
            if (result.ContainsKey(field.Source))
            {
                continue;
            }

            if (_valueSources.Contains(field.Source))
            {
                var info = _valueSources.GetRequiredInfo(field.Source);
                if (info.Members is { Count: > 0 } members)
                {
                    result[field.Source] = new SerialValue(members[0].Key, members[0].Text);
                    continue;
                }

                if (info.IsListable)
                {
                    try
                    {
                        var sourceInstance = _valueSources.ResolveSource(field.Source);
                        if (sourceInstance is IListableContextValueSource listable)
                        {
                            var page = await listable.ListAsync(new SerialValueQuery(Take: 1), ct).ConfigureAwait(false);
                            if (page.Items.Count > 0)
                            {
                                result[field.Source] = new SerialValue(page.Items[0].Key, page.Items[0].Text);
                                continue;
                            }
                        }
                    }
                    catch
                    {
                        // Preview gracefully falls back when dynamic listing is unavailable
                    }
                }
            }

            result[field.Source] = new SerialValue(field.Source, $"<{field.Source}>");
        }

        return result;
    }
}
