using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Seqodometer;

/// <summary>Fluent DI 組態建構器，供應用端設定發號規則、欄位值來源、倉儲實作與分散式鎖。</summary>
public sealed class SeqodometerBuilder
{
    internal SeqodometerBuilder(
        IServiceCollection services,
        SerialValueSourceRegistrationCollection valueSourceRegistrations,
        SeqodometerSequenceOptions sequenceOptions)
    {
        Services = services;
        ValueSourceRegistrations = valueSourceRegistrations;
        SequenceOptions = sequenceOptions;
    }

    /// <summary>底層 DI 服務集合。</summary>
    public IServiceCollection Services { get; }

    internal SerialValueSourceRegistrationCollection ValueSourceRegistrations { get; }
    internal SeqodometerSequenceOptions SequenceOptions { get; }

    /// <summary>註冊宣告式靜態樣板流水號規則。</summary>
    public SeqodometerBuilder DefineSequence(
        string name,
        string template,
        SequenceOverflow overflow = SequenceOverflow.Widen)
    {
        SequenceOptions.AddOrUpdate(new SequenceDefinition(name, template, overflow));
        return this;
    }

    /// <summary>註冊程式碼層（D 層）發號機預設定義。</summary>
    public SeqodometerBuilder DefineDispenser(SerialDefinition definition)
    {
        ArgumentNullException.ThrowIfNull(definition);
        Services.Configure<SeqodometerConfigurationOptions>(o => o.SetCodeDefault(definition));
        return this;
    }

    /// <summary>註冊靜態代碼集合。</summary>
    public SeqodometerBuilder AddCodeSet(
        string name,
        string? displayName,
        params SerialCodeSetMember[] members)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ValueSourceRegistrations.Register(name, (_, r) => r.AddCodeSet(name, displayName, members));
        return this;
    }

    /// <summary>註冊基於強型別列舉的靜態代碼集合。</summary>
    public SeqodometerBuilder AddCodeSet<TEnum>(
        string name,
        string? displayName,
        Func<TEnum, string> textSelector)
        where TEnum : struct, Enum
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(textSelector);
        ValueSourceRegistrations.Register(name, (_, r) => r.AddCodeSet(name, displayName, textSelector));
        return this;
    }

    /// <summary>向 DI 註冊動態情境值來源型別（以 Scoped 生命週期解析，安全支援建構子注入 Scoped 服務）。</summary>
    public SeqodometerBuilder AddContextValue<TSource>(string name, string? displayName = null)
        where TSource : class, IContextValueSource
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        Services.TryAddScoped<TSource>();
        var isListable = typeof(IListableContextValueSource).IsAssignableFrom(typeof(TSource));
        ValueSourceRegistrations.Register(
            name,
            (sp, r) => r.AddContextValue(name, displayName, () => sp.GetRequiredService<TSource>(), isListable));
        return this;
    }

    /// <summary>同時設定內建純記憶體計數器與定義倉儲（適合原型開發與測試）。</summary>
    public SeqodometerBuilder UseInMemoryStores()
    {
        Services.Replace(ServiceDescriptor.Singleton<ISequenceCounterRepository, InMemorySequenceCounterRepository>());
        Services.Replace(ServiceDescriptor.Singleton<ISerialDefinitionRepository, InMemorySerialDefinitionRepository>());
        return this;
    }

    /// <summary>註冊自訂計數器倉儲實作（預設以 Scoped 註冊以相容資料庫連線／交易生命週期）。</summary>
    public SeqodometerBuilder UseCounterRepository<TRepository>(ServiceLifetime lifetime = ServiceLifetime.Scoped)
        where TRepository : class, ISequenceCounterRepository
    {
        Services.Replace(ServiceDescriptor.Describe(typeof(ISequenceCounterRepository), typeof(TRepository), lifetime));
        return this;
    }

    /// <summary>註冊自訂發號機定義倉儲實作。</summary>
    public SeqodometerBuilder UseDefinitionRepository<TRepository>(ServiceLifetime lifetime = ServiceLifetime.Scoped)
        where TRepository : class, ISerialDefinitionRepository
    {
        Services.Replace(ServiceDescriptor.Describe(typeof(ISerialDefinitionRepository), typeof(TRepository), lifetime));
        return this;
    }

    /// <summary>替換 C 層唯讀外部定義來源。</summary>
    public SeqodometerBuilder UseDefinitionSource<TSource>(ServiceLifetime lifetime = ServiceLifetime.Singleton)
        where TSource : class, ISerialDefinitionSource
    {
        Services.Replace(ServiceDescriptor.Describe(typeof(ISerialDefinitionSource), typeof(TSource), lifetime));
        return this;
    }

    /// <summary>為定義倉儲啟用跨作用域共用的記憶體快取裝飾器。</summary>
    public SeqodometerBuilder UseDefinitionCache(TimeSpan ttl)
    {
        if (ttl <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(ttl), ttl, "Definition cache TTL must be positive.");
        }

        Services.Configure<SeqodometerConfigurationOptions>(o => o.DefinitionCacheTtl = ttl);
        return this;
    }

    /// <summary>抽換跨實例分散式鎖實作並選配鎖定選項（預設註冊為 Singleton，並同時可解析具體型別）。</summary>
    public SeqodometerBuilder UseDistributedLock<TDistributedLock>(
        Action<SeqodometerLockingOptions>? configure = null,
        ServiceLifetime lifetime = ServiceLifetime.Singleton)
        where TDistributedLock : class, IDistributedLock
    {
        Services.TryAdd(ServiceDescriptor.Describe(typeof(TDistributedLock), typeof(TDistributedLock), lifetime));
        Services.Replace(ServiceDescriptor.Describe(
            typeof(IDistributedLock),
            static sp => sp.GetRequiredService<TDistributedLock>(),
            lifetime));
        if (configure is not null)
        {
            Services.Configure(configure);
        }
        return this;
    }

    /// <summary>透過工廠委派抽換分散式鎖實作並選配鎖定選項。</summary>
    public SeqodometerBuilder UseDistributedLock(
        Func<IServiceProvider, IDistributedLock> factory,
        Action<SeqodometerLockingOptions>? configure = null,
        ServiceLifetime lifetime = ServiceLifetime.Singleton)
    {
        ArgumentNullException.ThrowIfNull(factory);
        Services.Replace(ServiceDescriptor.Describe(typeof(IDistributedLock), factory, lifetime));
        if (configure is not null)
        {
            Services.Configure(configure);
        }
        return this;
    }

    /// <summary>直接註冊指定的分散式鎖單例並選配鎖定選項。</summary>
    public SeqodometerBuilder UseDistributedLock(
        IDistributedLock distributedLock,
        Action<SeqodometerLockingOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(distributedLock);
        Services.Replace(ServiceDescriptor.Singleton(distributedLock));
        if (configure is not null)
        {
            Services.Configure(configure);
        }
        return this;
    }

    /// <summary>設定鎖定行為選項（例如鍵前綴與 <see cref="SeqodometerLockingOptions.RequireDistributedLock"/>）。</summary>
    public SeqodometerBuilder ConfigureLocking(Action<SeqodometerLockingOptions> configure)
    {
        ArgumentNullException.ThrowIfNull(configure);
        Services.Configure(configure);
        return this;
    }

    /// <summary>設定組態區段讀取路徑或程式碼層預設定義。</summary>
    public SeqodometerBuilder ConfigureOptions(Action<SeqodometerConfigurationOptions> configure)
    {
        ArgumentNullException.ThrowIfNull(configure);
        Services.Configure(configure);
        return this;
    }

    /// <summary>替換時鐘實作（同時註冊具體型別與 <see cref="ISerialClock"/> 轉發至同一實例）。</summary>
    public SeqodometerBuilder UseClock<TClock>(ServiceLifetime lifetime = ServiceLifetime.Singleton)
        where TClock : class, ISerialClock
    {
        Services.TryAdd(ServiceDescriptor.Describe(typeof(TClock), typeof(TClock), lifetime));
        Services.Replace(ServiceDescriptor.Describe(
            typeof(ISerialClock),
            static sp => sp.GetRequiredService<TClock>(),
            lifetime));
        return this;
    }

    /// <summary>透過工廠委派替換時鐘實作。</summary>
    public SeqodometerBuilder UseClock(
        Func<IServiceProvider, ISerialClock> factory,
        ServiceLifetime lifetime = ServiceLifetime.Singleton)
    {
        ArgumentNullException.ThrowIfNull(factory);
        Services.Replace(ServiceDescriptor.Describe(typeof(ISerialClock), factory, lifetime));
        return this;
    }

    /// <summary>直接註冊指定的時鐘單例實例。</summary>
    public SeqodometerBuilder UseClock(ISerialClock clock)
    {
        ArgumentNullException.ThrowIfNull(clock);
        Services.Replace(ServiceDescriptor.Singleton(clock));
        return this;
    }

    /// <summary>替換隔離範疇存取器實作（同時註冊具體型別與 <see cref="ISerialScopeAccessor"/> 轉發至同一實例）。</summary>
    public SeqodometerBuilder UseScopeAccessor<TAccessor>(ServiceLifetime lifetime = ServiceLifetime.Singleton)
        where TAccessor : class, ISerialScopeAccessor
    {
        Services.TryAdd(ServiceDescriptor.Describe(typeof(TAccessor), typeof(TAccessor), lifetime));
        Services.Replace(ServiceDescriptor.Describe(
            typeof(ISerialScopeAccessor),
            static sp => sp.GetRequiredService<TAccessor>(),
            lifetime));
        return this;
    }

    /// <summary>透過工廠委派替換隔離範疇存取器實作。</summary>
    public SeqodometerBuilder UseScopeAccessor(
        Func<IServiceProvider, ISerialScopeAccessor> factory,
        ServiceLifetime lifetime = ServiceLifetime.Singleton)
    {
        ArgumentNullException.ThrowIfNull(factory);
        Services.Replace(ServiceDescriptor.Describe(typeof(ISerialScopeAccessor), factory, lifetime));
        return this;
    }

    /// <summary>直接註冊指定的隔離範疇存取器單例實例。</summary>
    public SeqodometerBuilder UseScopeAccessor(ISerialScopeAccessor accessor)
    {
        ArgumentNullException.ThrowIfNull(accessor);
        Services.Replace(ServiceDescriptor.Singleton(accessor));
        return this;
    }
}
