using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Seqodometer;

/// <summary>Fluent DI 組態建構器，供應用端設定發號規則、欄位值來源、倉儲實作與分散式鎖。</summary>
public sealed class SeqodometerBuilder
{
    internal SeqodometerBuilder(
        IServiceCollection services,
        SerialValueSourceRegistrationCollection valueSourceRegistrations,
        SeqodometerSequenceOptions sequenceOptions,
        SeqodometerConfigurationOptions configurationOptions)
    {
        Services = services;
        ValueSourceRegistrations = valueSourceRegistrations;
        SequenceOptions = sequenceOptions;
        ConfigurationOptions = configurationOptions;
    }

    /// <summary>底層 DI 服務集合。</summary>
    public IServiceCollection Services { get; }

    internal SerialValueSourceRegistrationCollection ValueSourceRegistrations { get; }
    internal SeqodometerSequenceOptions SequenceOptions { get; }
    internal SeqodometerConfigurationOptions ConfigurationOptions { get; }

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
        ConfigurationOptions.SetCodeDefault(definition);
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

        ConfigurationOptions.DefinitionCacheTtl = ttl;
        return this;
    }

    /// <summary>抽換跨實例分散式鎖實作並選配鎖定選項（預設註冊為 Singleton）。</summary>
    public SeqodometerBuilder UseDistributedLock<TDistributedLock>(
        Action<SeqodometerLockingOptions>? configure = null,
        ServiceLifetime lifetime = ServiceLifetime.Singleton)
        where TDistributedLock : class, IDistributedLock
    {
        Services.Replace(ServiceDescriptor.Describe(typeof(IDistributedLock), typeof(TDistributedLock), lifetime));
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

    /// <summary>替換時鐘實作。</summary>
    public SeqodometerBuilder UseClock<TClock>(ServiceLifetime lifetime = ServiceLifetime.Singleton)
        where TClock : class, ISerialClock
    {
        Services.Replace(ServiceDescriptor.Describe(typeof(ISerialClock), typeof(TClock), lifetime));
        return this;
    }

    /// <summary>替換隔離範疇存取器實作。</summary>
    public SeqodometerBuilder UseScopeAccessor<TAccessor>(ServiceLifetime lifetime = ServiceLifetime.Singleton)
        where TAccessor : class, ISerialScopeAccessor
    {
        Services.Replace(ServiceDescriptor.Describe(typeof(ISerialScopeAccessor), typeof(TAccessor), lifetime));
        return this;
    }
}
