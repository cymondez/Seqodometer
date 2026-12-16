using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Seqodometer;

/// <summary>EF Core 倉儲橋接服務之 <see cref="IServiceCollection"/> 註冊擴充方法。</summary>
public static class SeqodometerEfCoreServiceCollectionExtensions
{
    /// <summary>將 <typeparamref name="TDbContext"/> 對應的 EF Core 計數器與發號機定義倉儲註冊至 DI 容器。</summary>
    /// <typeparam name="TDbContext">已在容器中註冊的標準 EF Core <see cref="DbContext"/> 型別。</typeparam>
    /// <param name="services">DI 服務集合。</param>
    /// <param name="configure">資料表名稱、併發重試與註冊範圍選項設定委派（選填）。</param>
    /// <returns>原 <see cref="IServiceCollection"/>。</returns>
    public static IServiceCollection AddSeqodometerEntityFrameworkCore<TDbContext>(
        this IServiceCollection services,
        Action<SeqodometerEfCoreOptions>? configure = null)
        where TDbContext : DbContext
    {
        ArgumentNullException.ThrowIfNull(services);

        var options = new SeqodometerEfCoreOptions();
        configure?.Invoke(options);

        services.Replace(ServiceDescriptor.Singleton(options));
        services.TryAddScoped<ISeqodometerDbContextAccessor<TDbContext>, DefaultDbContextAccessor<TDbContext>>();

        if (options.IncludeCounters)
        {
            services.Replace(ServiceDescriptor.Scoped<ISequenceCounterRepository>(static sp =>
                new EfCoreSequenceCounterRepository<TDbContext>(
                    sp.GetRequiredService<ISeqodometerDbContextAccessor<TDbContext>>(),
                    sp.GetRequiredService<SeqodometerEfCoreOptions>())));
        }

        if (options.IncludeDefinitions)
        {
            services.Replace(ServiceDescriptor.Scoped<ISerialDefinitionRepository>(static sp =>
                new EfCoreSerialDefinitionRepository<TDbContext>(
                    sp.GetRequiredService<ISeqodometerDbContextAccessor<TDbContext>>(),
                    sp.GetService<TimeProvider>())));
        }

        return services;
    }
}
