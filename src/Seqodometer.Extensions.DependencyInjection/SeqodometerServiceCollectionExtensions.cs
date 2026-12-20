using System.Collections.Concurrent;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace Seqodometer;

/// <summary>Microsoft DI 容器註冊擴充方法。</summary>
public static class SeqodometerServiceCollectionExtensions
{
    /// <summary>註冊 Seqodometer 核心發號機與流水號服務至 <see cref="IServiceCollection"/>（可多次呼叫以組合不同模組設定）。</summary>
    /// <param name="services">DI 服務集合。</param>
    /// <param name="configure">Fluent 設定委派（選填）。</param>
    /// <returns>原 <see cref="IServiceCollection"/> 以利繼續鏈式註冊選配套件。</returns>
    public static IServiceCollection AddSeqodometer(
        this IServiceCollection services,
        Action<SeqodometerBuilder>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(services);

        var valueSourceRegistrations = GetOrAddSingletonInstance<SerialValueSourceRegistrationCollection>(services);
        var sequenceOptions = GetOrAddSingletonInstance<SeqodometerSequenceOptions>(services);

        services.AddOptions<SeqodometerLockingOptions>();
        services.AddOptions<SeqodometerConfigurationOptions>();

        var builder = new SeqodometerBuilder(services, valueSourceRegistrations, sequenceOptions);
        configure?.Invoke(builder);

        services.TryAddSingleton<SerialTemplateCache>();
        services.TryAddSingleton<ISerialMessageFormatter, EmbeddedSerialMessageFormatter>();
        services.TryAddSingleton<ISerialClock>(static _ => new SystemSerialClock());
        services.TryAddSingleton<ISerialScopeAccessor, AsyncLocalSerialScopeAccessor>();
        services.TryAddSingleton<IDistributedLock, LocalDistributedLock>();

        // Default stores when caller doesn't configure an external repository
        services.TryAddSingleton<ISequenceCounterRepository, InMemorySequenceCounterRepository>();
        services.TryAddSingleton<ISerialDefinitionRepository, InMemorySerialDefinitionRepository>();

        // Default C-tier source from IConfiguration when available
        services.TryAddSingleton<ISerialDefinitionSource>(static sp =>
        {
            var config = sp.GetService<IConfiguration>();
            if (config is null)
            {
                return new DictionarySerialDefinitionSource(Array.Empty<SerialDefinition>());
            }

            var opts = sp.GetRequiredService<IOptions<SeqodometerConfigurationOptions>>();
            return new ConfigurationSerialDefinitionSource(config, opts);
        });

        services.TryAddEnumerable(
            ServiceDescriptor.Singleton<IValidateOptions<SeqodometerLockingOptions>, SeqodometerLockingOptionsPostConfigure>());
        services.TryAddEnumerable(
            ServiceDescriptor.Singleton<IValidateOptions<SeqodometerConfigurationOptions>, SeqodometerOptionsValidator>());

        // Ensure ValidateOnStart works with Generic Host as well as bare ServiceProvider calls
        services.AddOptions<SeqodometerLockingOptions>().ValidateOnStart();
        services.AddOptions<SeqodometerConfigurationOptions>().ValidateOnStart();

        services.TryAddSingleton<SharedDefinitionCacheStore>();
        services.TryAddScoped(static sp =>
            sp.GetRequiredService<SerialValueSourceRegistrationCollection>().CreateScopedRegistry(sp));

        services.TryAddScoped(static sp => ValidateAndUnwrapLockingOptions(sp));

        services.TryAddScoped(static sp =>
        {
            _ = sp.GetRequiredService<SeqodometerLockingOptions>();
            var cfg = ValidateAndGetConfigurationOptions(sp);
            var repo = sp.GetRequiredService<ISerialDefinitionRepository>();
            if (cfg.DefinitionCacheTtl is { } ttl && repo is not SharedCachingDefinitionRepositoryProxy)
            {
                var cacheStore = sp.GetRequiredService<SharedDefinitionCacheStore>();
                repo = new SharedCachingDefinitionRepositoryProxy(repo, cacheStore, ttl);
            }

            var source = sp.GetRequiredService<ISerialDefinitionSource>();
            return new SerialDefinitionResolver(repo, source, cfg.CodeDefaults);
        });

        services.TryAddScoped<ISerialDispenserFactory>(static sp => new SerialDispenserFactory(
            sp.GetRequiredService<SerialDefinitionResolver>(),
            sp.GetRequiredService<SerialTemplateCache>(),
            sp.GetRequiredService<ISequenceCounterRepository>(),
            sp.GetRequiredService<ISerialScopeAccessor>(),
            sp.GetRequiredService<ISerialClock>(),
            sp.GetRequiredService<SerialValueSourceRegistry>(),
            sp.GetRequiredService<IDistributedLock>(),
            sp.GetRequiredService<SeqodometerLockingOptions>(),
            sp.GetRequiredService<ISerialMessageFormatter>()));

        services.TryAddScoped<ISerialDispenserManager>(static sp =>
        {
            var cfg = sp.GetRequiredService<IOptions<SeqodometerConfigurationOptions>>().Value;
            var repo = sp.GetRequiredService<ISerialDefinitionRepository>();
            if (cfg.DefinitionCacheTtl is { } ttl && repo is not SharedCachingDefinitionRepositoryProxy)
            {
                var cacheStore = sp.GetRequiredService<SharedDefinitionCacheStore>();
                repo = new SharedCachingDefinitionRepositoryProxy(repo, cacheStore, ttl);
            }

            return new SerialDispenserManager(
                sp.GetRequiredService<SerialDefinitionResolver>(),
                repo,
                sp.GetRequiredService<SerialTemplateCache>(),
                sp.GetRequiredService<ISerialScopeAccessor>(),
                sp.GetRequiredService<ISerialClock>(),
                sp.GetRequiredService<SerialValueSourceRegistry>(),
                sp.GetRequiredService<IDistributedLock>(),
                sp.GetRequiredService<SeqodometerLockingOptions>(),
                sp.GetRequiredService<ISerialMessageFormatter>());
        });

        services.TryAddScoped<ISequenceCodeGenerator>(static sp => new SequenceCodeGenerator(
            sp.GetRequiredService<SeqodometerSequenceOptions>(),
            sp.GetRequiredService<ISequenceCounterRepository>(),
            sp.GetRequiredService<ISerialClock>(),
            sp.GetRequiredService<ISerialScopeAccessor>(),
            sp.GetRequiredService<IDistributedLock>(),
            sp.GetRequiredService<SeqodometerLockingOptions>()));

        return services;
    }

    private static TService GetOrAddSingletonInstance<TService>(IServiceCollection services)
        where TService : class, new()
    {
        for (var i = 0; i < services.Count; i++)
        {
            if (services[i].ServiceType == typeof(TService) && services[i].ImplementationInstance is TService existing)
            {
                return existing;
            }
        }

        var created = new TService();
        services.TryAddSingleton(created);
        return created;
    }

    private static SeqodometerLockingOptions ValidateAndUnwrapLockingOptions(IServiceProvider sp)
    {
        try
        {
            return sp.GetRequiredService<IOptions<SeqodometerLockingOptions>>().Value;
        }
        catch (OptionsValidationException ex)
        {
            throw new InvalidOperationException(ex.Message, ex);
        }
    }

    private static SeqodometerConfigurationOptions ValidateAndGetConfigurationOptions(IServiceProvider sp)
    {
        try
        {
            return sp.GetRequiredService<IOptions<SeqodometerConfigurationOptions>>().Value;
        }
        catch (OptionsValidationException ex)
        {
            throw new SerialValidationException([], [.. ex.Failures]);
        }
    }

    private sealed class SharedDefinitionCacheStore
    {
        private const int MaxEntries = CachingSerialDefinitionRepository.DefaultMaxEntries;
        private long _lastSweepTicks = TimeProvider.System.GetUtcNow().UtcTicks;

        public ConcurrentDictionary<(string? Scope, string Name), (SerialDefinition? Value, DateTimeOffset ExpiresAt)> Items { get; } = new();
        public ConcurrentDictionary<string, (IReadOnlyList<SerialDefinition> Value, DateTimeOffset ExpiresAt)> Lists { get; } = new(StringComparer.Ordinal);
        public (IReadOnlyList<SerialDefinition> Value, DateTimeOffset ExpiresAt)? GlobalList { get; set; }
        public Lock SyncRoot { get; } = new();

        public void SetItem((string? Scope, string Name) key, SerialDefinition? value, DateTimeOffset now, TimeSpan ttl)
        {
            var lastSweep = Interlocked.Read(ref _lastSweepTicks);
            var inserting = !Items.ContainsKey(key);
            if (now.UtcTicks - lastSweep >= ttl.Ticks || (inserting && Items.Count >= MaxEntries))
            {
                foreach (var pair in Items)
                {
                    if (pair.Value.ExpiresAt <= now)
                    {
                        Items.TryRemove(pair.Key, out _);
                    }
                }

                Interlocked.Exchange(ref _lastSweepTicks, now.UtcTicks);

                if (inserting && Items.Count >= MaxEntries)
                {
                    var victims = Items
                        .OrderBy(static p => p.Value.Value is null ? 0 : 1)
                        .ThenBy(static p => p.Value.ExpiresAt)
                        .Take(Items.Count - MaxEntries + 1)
                        .Select(static p => p.Key)
                        .ToArray();

                    foreach (var victim in victims)
                    {
                        Items.TryRemove(victim, out _);
                    }
                }
            }

            Items[key] = (value, now + ttl);
        }

        public void SetScopedList(string scope, IReadOnlyList<SerialDefinition> value, DateTimeOffset now, TimeSpan ttl)
        {
            if (!Lists.ContainsKey(scope) && Lists.Count >= MaxEntries)
            {
                foreach (var pair in Lists)
                {
                    if (pair.Value.ExpiresAt <= now)
                    {
                        Lists.TryRemove(pair.Key, out _);
                    }
                }

                if (Lists.Count >= MaxEntries)
                {
                    var victims = Lists
                        .OrderBy(static p => p.Value.ExpiresAt)
                        .Take(Lists.Count - MaxEntries + 1)
                        .Select(static p => p.Key)
                        .ToArray();

                    foreach (var victim in victims)
                    {
                        Lists.TryRemove(victim, out _);
                    }
                }
            }

            Lists[scope] = (value, now + ttl);
        }
    }

    private sealed class SharedCachingDefinitionRepositoryProxy(
        ISerialDefinitionRepository inner,
        SharedDefinitionCacheStore store,
        TimeSpan ttl) : ISerialDefinitionRepository
    {
        private readonly TimeProvider _clock = TimeProvider.System;

        public async Task<SerialDefinition?> FindAsync(string name, string? scope = null, CancellationToken ct = default)
        {
            var now = _clock.GetUtcNow();
            if (store.Items.TryGetValue((scope, name), out var entry) && entry.ExpiresAt > now)
            {
                return entry.Value;
            }

            var loaded = await inner.FindAsync(name, scope, ct).ConfigureAwait(false);
            store.SetItem((scope, name), loaded, _clock.GetUtcNow(), ttl);
            return loaded;
        }

        public async Task<IReadOnlyList<SerialDefinition>> GetListAsync(string? scope = null, CancellationToken ct = default)
        {
            var now = _clock.GetUtcNow();
            if (scope is null)
            {
                lock (store.SyncRoot)
                {
                    if (store.GlobalList is { } g && g.ExpiresAt > now)
                    {
                        return g.Value;
                    }
                }
            }
            else if (store.Lists.TryGetValue(scope, out var entry) && entry.ExpiresAt > now)
            {
                return entry.Value;
            }

            var loaded = await inner.GetListAsync(scope, ct).ConfigureAwait(false);
            var writeNow = _clock.GetUtcNow();
            if (scope is null)
            {
                lock (store.SyncRoot)
                {
                    store.GlobalList = (loaded, writeNow + ttl);
                }
            }
            else
            {
                store.SetScopedList(scope, loaded, writeNow, ttl);
            }

            foreach (var def in loaded)
            {
                store.SetItem((scope, def.Name), def, writeNow, ttl);
            }

            return loaded;
        }

        public async Task SaveAsync(SerialDefinition definition, string? scope = null, CancellationToken ct = default)
        {
            await inner.SaveAsync(definition, scope, ct).ConfigureAwait(false);
            Invalidate(definition.Name, scope);
        }

        public async Task<bool> DeleteAsync(string name, string? scope = null, CancellationToken ct = default)
        {
            var deleted = await inner.DeleteAsync(name, scope, ct).ConfigureAwait(false);
            Invalidate(name, scope);
            return deleted;
        }

        private void Invalidate(string name, string? scope)
        {
            store.Items.TryRemove((scope, name), out _);
            if (scope is null)
            {
                lock (store.SyncRoot)
                {
                    store.GlobalList = null;
                }
            }
            else
            {
                store.Lists.TryRemove(scope, out _);
            }
        }
    }
}
