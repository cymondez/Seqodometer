using Microsoft.EntityFrameworkCore;

namespace Seqodometer;

/// <summary>EF Core <see cref="ModelBuilder"/> 設定擴充方法，於任意標準 <see cref="DbContext"/> 中映射 Seqodometer 資料表。</summary>
public static class SeqodometerEfCoreModelBuilderExtensions
{
    /// <summary>將 Seqodometer 內部持久化資料表加入目前的 EF Core 模型。</summary>
    /// <param name="modelBuilder">EF Core 模型建構器。</param>
    /// <param name="configure">資料表名稱、Schema 與包含範圍設定委派（選填）。</param>
    /// <param name="databaseProviderName">選填資料庫提供者名稱（保留相容性；索引已採全資料庫通用非過濾形式）。</param>
    /// <returns>原 <see cref="ModelBuilder"/>。</returns>
    public static ModelBuilder ConfigureSeqodometer(
        this ModelBuilder modelBuilder,
        Action<SeqodometerEfCoreOptions>? configure = null,
        string? databaseProviderName = null)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);
        _ = databaseProviderName;

        var options = new SeqodometerEfCoreOptions();
        configure?.Invoke(options);

        if (options.IncludeCounters)
        {
            modelBuilder.Entity<SequenceCounterRow>(b =>
            {
                b.ToTable(options.CounterTableName, options.Schema);
                b.HasKey(static e => e.Id);
                b.Property(static e => e.Id).HasColumnName("id").ValueGeneratedOnAdd();
                b.Property(static e => e.ScopeKey).HasColumnName("scope_key").HasMaxLength(SequenceNumberLimits.ScopeLength + 2).IsRequired();
                b.Property(static e => e.PeriodKey).HasColumnName("period_key").HasMaxLength(SequenceNumberLimits.PeriodLength + 2).IsRequired();
                b.Property(static e => e.Scope).HasColumnName("scope").HasMaxLength(SequenceNumberLimits.ScopeLength);
                b.Property(static e => e.Name).HasColumnName("name").HasMaxLength(SequenceNumberLimits.NameLength).IsRequired();
                b.Property(static e => e.Period).HasColumnName("period").HasMaxLength(SequenceNumberLimits.PeriodLength);
                b.Property(static e => e.Value).HasColumnName("value").IsConcurrencyToken().IsRequired();

                b.HasIndex(static e => new { e.ScopeKey, e.Name, e.PeriodKey })
                    .IsUnique()
                    .HasDatabaseName($"ux_{options.CounterTableName}_snp");
            });
        }

        if (options.IncludeDefinitions)
        {
            modelBuilder.Entity<SerialDefinitionRow>(b =>
            {
                b.ToTable(options.DefinitionTableName, options.Schema);
                b.HasKey(static e => e.Id);
                b.Property(static e => e.Id).HasColumnName("id").ValueGeneratedOnAdd();
                b.Property(static e => e.ScopeKey).HasColumnName("scope_key").HasMaxLength(SequenceNumberLimits.ScopeLength + 2).IsRequired();
                b.Property(static e => e.Scope).HasColumnName("scope").HasMaxLength(SequenceNumberLimits.ScopeLength);
                b.Property(static e => e.Name).HasColumnName("name").HasMaxLength(SerialDefinition.MaxNameLength).IsRequired();
                b.Property(static e => e.PayloadJson).HasColumnName("payload_json").IsRequired();
                b.Property(static e => e.UpdatedAtUtc).HasColumnName("updated_at_utc").IsRequired();

                b.HasIndex(static e => new { e.ScopeKey, e.Name })
                    .IsUnique()
                    .HasDatabaseName($"ux_{options.DefinitionTableName}_sn");
            });
        }

        return modelBuilder;
    }
}
