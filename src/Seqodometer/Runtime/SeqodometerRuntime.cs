namespace Seqodometer;

/// <summary>
/// 無 DI 容器的純 C# 啟動入口：零外部套件相依即可組裝並執行完整的 <c>Seqodometer</c> 服務。
/// </summary>
public sealed class SeqodometerRuntime : IAsyncDisposable, IDisposable
{
    private readonly List<object> _ownedDisposables = [];

    private SeqodometerRuntime(
        ISerialDispenserFactory dispenserFactory,
        ISerialDispenserManager dispenserManager,
        ISequenceCodeGenerator codeGenerator,
        ISequenceCounterRepository counterRepository,
        ISerialDefinitionRepository definitionRepository,
        IDistributedLock distributedLock,
        ISerialScopeAccessor scopeAccessor,
        ISerialClock clock,
        ISerialMessageFormatter messageFormatter)
    {
        DispenserFactory = dispenserFactory;
        DispenserManager = dispenserManager;
        CodeGenerator = codeGenerator;
        CounterRepository = counterRepository;
        DefinitionRepository = definitionRepository;
        DistributedLock = distributedLock;
        ScopeAccessor = scopeAccessor;
        Clock = clock;
        MessageFormatter = messageFormatter;
    }

    /// <summary>高頻發號機工廠門面。</summary>
    public ISerialDispenserFactory DispenserFactory { get; }

    /// <summary>後台管理與預覽驗證門面。</summary>
    public ISerialDispenserManager DispenserManager { get; }

    /// <summary>宣告式靜態樣板流水號門面。</summary>
    public ISequenceCodeGenerator CodeGenerator { get; }

    /// <summary>啟用中的計數器倉儲。</summary>
    public ISequenceCounterRepository CounterRepository { get; }

    /// <summary>啟用中的發號機定義倉儲（若設定快取則為快取裝飾器）。</summary>
    public ISerialDefinitionRepository DefinitionRepository { get; }

    /// <summary>啟用中的分散式鎖。</summary>
    public IDistributedLock DistributedLock { get; }

    /// <summary>啟用中的隔離範疇存取器。</summary>
    public ISerialScopeAccessor ScopeAccessor { get; }

    /// <summary>啟用中的時鐘。</summary>
    public ISerialClock Clock { get; }

    /// <summary>啟用中的驗證訊息格式化器。</summary>
    public ISerialMessageFormatter MessageFormatter { get; }

    /// <summary>以純 C# 組態工廠建立並啟動 <see cref="SeqodometerRuntime"/>。</summary>
    /// <param name="configure">設定委派。</param>
    /// <returns>就緒可立即取號的執行期實例。</returns>
    public static SeqodometerRuntime Create(Action<SeqodometerRuntimeOptions> configure)
    {
        ArgumentNullException.ThrowIfNull(configure);

        var options = new SeqodometerRuntimeOptions();
        configure(options);

        var distributedLock = options.DistributedLock ?? new LocalDistributedLock();
        DistributedLockGuard.ValidateConfiguration(distributedLock, options.LockingOptions);

        var formatter = options.MessageFormatter ?? new EmbeddedSerialMessageFormatter();
        foreach (var def in options.CodeDefaults.Values)
        {
            var errors = SerialDefinitionValidator.Validate(def, options.ValueSourceRegistry.Contains);
            if (errors.Count > 0)
            {
                throw new SerialValidationException(errors, errors.Select(formatter.Format).ToArray());
            }
        }

        var counterRepo = options.CounterRepository ?? new InMemorySequenceCounterRepository();
        var rawDefRepo = options.DefinitionRepository ?? new InMemorySerialDefinitionRepository();
        var defRepo = options.DefinitionCacheTtl is { } ttl
            ? new CachingSerialDefinitionRepository(rawDefRepo, ttl, options.DefinitionCacheTimeProvider)
            : rawDefRepo;

        var clock = options.Clock ?? new SystemSerialClock();
        var scopeAccessor = options.ScopeAccessor ?? new AsyncLocalSerialScopeAccessor();
        var templateCache = new SerialTemplateCache();
        var resolver = new SerialDefinitionResolver(defRepo, options.DefinitionSource, options.CodeDefaults);

        var factory = new SerialDispenserFactory(
            resolver,
            templateCache,
            counterRepo,
            scopeAccessor,
            clock,
            options.ValueSourceRegistry,
            distributedLock,
            options.LockingOptions,
            formatter);

        var manager = new SerialDispenserManager(
            resolver,
            defRepo,
            templateCache,
            scopeAccessor,
            clock,
            options.ValueSourceRegistry,
            distributedLock,
            options.LockingOptions,
            formatter);

        var codeGenerator = new SequenceCodeGenerator(
            options.SequenceOptions,
            counterRepo,
            clock,
            scopeAccessor,
            distributedLock,
            options.LockingOptions);

        var runtime = new SeqodometerRuntime(
            factory,
            manager,
            codeGenerator,
            counterRepo,
            defRepo,
            distributedLock,
            scopeAccessor,
            clock,
            formatter);

        if (options.CounterRepository is null) runtime._ownedDisposables.Add(counterRepo);
        if (options.DefinitionRepository is null) runtime._ownedDisposables.Add(rawDefRepo);
        if (options.DistributedLock is null) runtime._ownedDisposables.Add(distributedLock);

        return runtime;
    }

    /// <inheritdoc />
    public void Dispose()
    {
        foreach (var item in _ownedDisposables)
        {
            if (item is IDisposable d)
            {
                d.Dispose();
            }
        }
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        foreach (var item in _ownedDisposables)
        {
            if (item is IAsyncDisposable ad)
            {
                await ad.DisposeAsync().ConfigureAwait(false);
            }
            else if (item is IDisposable d)
            {
                d.Dispose();
            }
        }
    }
}
