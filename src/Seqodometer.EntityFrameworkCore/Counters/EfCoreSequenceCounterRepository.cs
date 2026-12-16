using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Seqodometer;

/// <summary>基於 EF Core 與 <c>CasSequenceCounterRepositoryBase</c> 的計數器倉儲實作（不污染共用 <see cref="DbContext"/> 追蹤狀態）。</summary>
/// <typeparam name="TDbContext">包含 Seqodometer 資料表映射的 <see cref="DbContext"/> 型別。</typeparam>
public sealed class EfCoreSequenceCounterRepository<TDbContext> : CasSequenceCounterRepositoryBase
    where TDbContext : DbContext
{
    private readonly ISeqodometerDbContextAccessor<TDbContext> _accessor;

    /// <summary>直接使用 <typeparamref name="TDbContext"/> 實例建立（適合無 DI 容器之純 C# 環境）。</summary>
    public EfCoreSequenceCounterRepository(TDbContext dbContext, SeqodometerEfCoreOptions? options = null)
        : this(new DefaultDbContextAccessor<TDbContext>(dbContext), options)
    {
    }

    /// <summary>透過資料庫路由存取器建立（支援 DI 作用域與多庫分離）。</summary>
    [ActivatorUtilitiesConstructor]
    public EfCoreSequenceCounterRepository(
        ISeqodometerDbContextAccessor<TDbContext> accessor,
        SeqodometerEfCoreOptions? options = null)
        : base((options ?? new SeqodometerEfCoreOptions()).MaxConcurrencyRetries)
    {
        _accessor = accessor ?? throw new ArgumentNullException(nameof(accessor));
    }

    /// <inheritdoc />
    protected override async Task<(bool Succeeded, long? Value)> TryIncrementOnceAsync(
        SequenceCounterKey key,
        long? maxValue,
        CancellationToken ct)
    {
        var db = await _accessor.GetDbContextAsync(SeqodometerDbKind.Counter, ct).ConfigureAwait(false);
        if (!db.Database.IsRelational())
        {
            return await TryIncrementNonRelationalAsync(db, key, maxValue, ct).ConfigureAwait(false);
        }

        var set = db.Set<SequenceCounterRow>();
        var scopeKey = EfCoreRelationalSqlHelper.NormalizeScopeKey(key.Scope);
        var periodKey = EfCoreRelationalSqlHelper.NormalizePeriodKey(key.Period);
        var name = key.Name;

        var existing = await set
            .AsNoTracking()
            .Where(r => r.ScopeKey == scopeKey && r.Name == name && r.PeriodKey == periodKey)
            .Select(static r => new { r.Id, r.Value })
            .FirstOrDefaultAsync(ct)
            .ConfigureAwait(false);

        if (existing is not null)
        {
            if (maxValue.HasValue && existing.Value >= maxValue.Value)
            {
                return (true, null);
            }

            var expectedValue = existing.Value;
            var nextValue = expectedValue + 1;
            var affected = await set
                .Where(r => r.Id == existing.Id && r.Value == expectedValue)
                .ExecuteUpdateAsync(s => s.SetProperty(static r => r.Value, nextValue), ct)
                .ConfigureAwait(false);

            return affected > 0 ? (true, nextValue) : (false, null);
        }

        var tx = db.Database.CurrentTransaction;
        string? savepointName = null;
        if (tx is not null && tx.SupportsSavepoints)
        {
            savepointName = $"seq_cnt_{Guid.NewGuid():N}";
            await tx.CreateSavepointAsync(savepointName, ct).ConfigureAwait(false);
        }

        try
        {
            await EfCoreRelationalSqlHelper.ExecuteInsertAsync(
                db,
                typeof(SequenceCounterRow),
                [
                    (nameof(SequenceCounterRow.ScopeKey), scopeKey),
                    (nameof(SequenceCounterRow.PeriodKey), periodKey),
                    (nameof(SequenceCounterRow.Scope), key.Scope),
                    (nameof(SequenceCounterRow.Name), name),
                    (nameof(SequenceCounterRow.Period), key.Period),
                    (nameof(SequenceCounterRow.Value), 1L),
                ],
                ct).ConfigureAwait(false);

            if (savepointName is not null && tx is not null)
            {
                await tx.ReleaseSavepointAsync(savepointName, ct).ConfigureAwait(false);
            }

            return (true, 1L);
        }
        catch (DbException ex) when (EfCoreRelationalSqlHelper.IsUniqueConstraintViolation(ex))
        {
            if (savepointName is not null && tx is not null)
            {
                await tx.RollbackToSavepointAsync(savepointName, ct).ConfigureAwait(false);
            }

            return (false, null);
        }
    }

    private static async Task<(bool Succeeded, long? Value)> TryIncrementNonRelationalAsync(
        DbContext db,
        SequenceCounterKey key,
        long? maxValue,
        CancellationToken ct)
    {
        var set = db.Set<SequenceCounterRow>();
        var scopeKey = EfCoreRelationalSqlHelper.NormalizeScopeKey(key.Scope);
        var periodKey = EfCoreRelationalSqlHelper.NormalizePeriodKey(key.Period);
        var name = key.Name;

        var row = await set.FirstOrDefaultAsync(
            r => r.ScopeKey == scopeKey && r.Name == name && r.PeriodKey == periodKey,
            ct).ConfigureAwait(false);

        if (row is not null)
        {
            if (maxValue.HasValue && row.Value >= maxValue.Value)
            {
                return (true, null);
            }

            row.Value += 1;
            try
            {
                await db.SaveChangesAsync(ct).ConfigureAwait(false);
                return (true, row.Value);
            }
            catch (DbUpdateConcurrencyException)
            {
                db.Entry(row).State = EntityState.Detached;
                return (false, null);
            }
        }

        var newRow = new SequenceCounterRow
        {
            ScopeKey = scopeKey,
            PeriodKey = periodKey,
            Scope = key.Scope,
            Name = name,
            Period = key.Period,
            Value = 1L,
        };

        set.Add(newRow);
        try
        {
            await db.SaveChangesAsync(ct).ConfigureAwait(false);
            return (true, 1L);
        }
        catch (DbUpdateException)
        {
            db.Entry(newRow).State = EntityState.Detached;
            return (false, null);
        }
    }
}
