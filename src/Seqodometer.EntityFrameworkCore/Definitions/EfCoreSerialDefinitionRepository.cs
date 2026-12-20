using System.Data.Common;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Seqodometer;

/// <summary>基於 EF Core 的發號機定義倉儲實作（採無追蹤直接寫入／更新，不干擾共用 <see cref="DbContext"/> 交易內其他實體）。</summary>
/// <typeparam name="TDbContext">包含 Seqodometer 資料表映射的 <see cref="DbContext"/> 型別。</typeparam>
public sealed class EfCoreSerialDefinitionRepository<TDbContext> : ISerialDefinitionRepository
    where TDbContext : DbContext
{
    private readonly ISeqodometerDbContextAccessor<TDbContext> _accessor;
    private readonly TimeProvider _timeProvider;

    /// <summary>直接使用 <typeparamref name="TDbContext"/> 實例建立（適合無 DI 容器之純 C# 環境）。</summary>
    public EfCoreSerialDefinitionRepository(TDbContext dbContext, TimeProvider? timeProvider = null)
        : this(new DefaultDbContextAccessor<TDbContext>(dbContext), timeProvider)
    {
    }

    /// <summary>透過資料庫路由存取器建立（支援 DI 作用域與多庫分離）。</summary>
    [ActivatorUtilitiesConstructor]
    public EfCoreSerialDefinitionRepository(
        ISeqodometerDbContextAccessor<TDbContext> accessor,
        TimeProvider? timeProvider = null)
    {
        _accessor = accessor ?? throw new ArgumentNullException(nameof(accessor));
        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    /// <inheritdoc />
    public async Task<SerialDefinition?> FindAsync(string name, string? scope = null, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        var db = await _accessor.GetDbContextAsync(SeqodometerDbKind.Definition, ct).ConfigureAwait(false);
        var scopeKey = EfCoreRelationalSqlHelper.NormalizeScopeKey(scope);
        var row = await db.Set<SerialDefinitionRow>()
            .AsNoTracking()
            .FirstOrDefaultAsync(r => r.ScopeKey == scopeKey && r.Name == name, ct)
            .ConfigureAwait(false);

        return row is null ? null : Deserialize(row);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<SerialDefinition>> GetListAsync(string? scope = null, CancellationToken ct = default)
    {
        var db = await _accessor.GetDbContextAsync(SeqodometerDbKind.Definition, ct).ConfigureAwait(false);
        var scopeKey = EfCoreRelationalSqlHelper.NormalizeScopeKey(scope);
        var rows = await db.Set<SerialDefinitionRow>()
            .AsNoTracking()
            .Where(r => r.ScopeKey == scopeKey)
            .OrderBy(static r => r.Name)
            .ToListAsync(ct)
            .ConfigureAwait(false);

        return [.. rows.Select(Deserialize)];
    }

    /// <inheritdoc />
    public async Task SaveAsync(SerialDefinition definition, string? scope = null, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(definition);
        ArgumentException.ThrowIfNullOrWhiteSpace(definition.Name);

        var db = await _accessor.GetDbContextAsync(SeqodometerDbKind.Definition, ct).ConfigureAwait(false);
        var scopeKey = EfCoreRelationalSqlHelper.NormalizeScopeKey(scope);
        var name = definition.Name;
        var json = JsonSerializer.Serialize(definition, SerialJson.Options);
        var now = _timeProvider.GetUtcNow();

        if (!db.Database.IsRelational())
        {
            await SaveNonRelationalAsync(db, scopeKey, scope, name, json, now, ct).ConfigureAwait(false);
            return;
        }

        var set = db.Set<SerialDefinitionRow>();
        for (var attempt = 0; attempt < 2; attempt++)
        {
            var updated = await set
                .Where(r => r.ScopeKey == scopeKey && r.Name == name)
                .ExecuteUpdateAsync(s => s
                    .SetProperty(static r => r.PayloadJson, json)
                    .SetProperty(static r => r.UpdatedAtUtc, now),
                    ct)
                .ConfigureAwait(false);

            if (updated > 0)
            {
                return;
            }

            var tx = db.Database.CurrentTransaction;
            string? savepointName = null;
            if (tx is not null && tx.SupportsSavepoints)
            {
                savepointName = $"seq_def_{Guid.NewGuid():N}";
                await tx.CreateSavepointAsync(savepointName, ct).ConfigureAwait(false);
            }

            try
            {
                await EfCoreRelationalSqlHelper.ExecuteInsertAsync(
                    db,
                    typeof(SerialDefinitionRow),
                    [
                        (nameof(SerialDefinitionRow.ScopeKey), scopeKey),
                        (nameof(SerialDefinitionRow.Scope), scope),
                        (nameof(SerialDefinitionRow.Name), name),
                        (nameof(SerialDefinitionRow.PayloadJson), json),
                        (nameof(SerialDefinitionRow.UpdatedAtUtc), now),
                    ],
                    ct).ConfigureAwait(false);

                if (savepointName is not null && tx is not null)
                {
                    await tx.ReleaseSavepointAsync(savepointName, ct).ConfigureAwait(false);
                }

                return;
            }
            catch (DbException ex) when (attempt == 0 && EfCoreRelationalSqlHelper.IsUniqueConstraintViolation(ex))
            {
                if (savepointName is not null && tx is not null)
                {
                    await tx.RollbackToSavepointAsync(savepointName, ct).ConfigureAwait(false);
                }
            }
        }
    }

    /// <inheritdoc />
    public async Task<bool> DeleteAsync(string name, string? scope = null, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        var db = await _accessor.GetDbContextAsync(SeqodometerDbKind.Definition, ct).ConfigureAwait(false);
        var scopeKey = EfCoreRelationalSqlHelper.NormalizeScopeKey(scope);
        var set = db.Set<SerialDefinitionRow>();

        if (!db.Database.IsRelational())
        {
            var existing = await set.FirstOrDefaultAsync(r => r.ScopeKey == scopeKey && r.Name == name, ct).ConfigureAwait(false);
            if (existing is null)
            {
                return false;
            }

            set.Remove(existing);
            await db.SaveChangesAsync(ct).ConfigureAwait(false);
            return true;
        }

        var deleted = await set
            .Where(r => r.ScopeKey == scopeKey && r.Name == name)
            .ExecuteDeleteAsync(ct)
            .ConfigureAwait(false);

        return deleted > 0;
    }

    private static async Task SaveNonRelationalAsync(
        DbContext db,
        string scopeKey,
        string? scope,
        string name,
        string json,
        DateTimeOffset now,
        CancellationToken ct)
    {
        var set = db.Set<SerialDefinitionRow>();
        var existing = await set.FirstOrDefaultAsync(r => r.ScopeKey == scopeKey && r.Name == name, ct).ConfigureAwait(false);
        if (existing is not null)
        {
            existing.PayloadJson = json;
            existing.UpdatedAtUtc = now;
        }
        else
        {
            set.Add(new SerialDefinitionRow
            {
                ScopeKey = scopeKey,
                Scope = scope,
                Name = name,
                PayloadJson = json,
                UpdatedAtUtc = now,
            });
        }

        await db.SaveChangesAsync(ct).ConfigureAwait(false);
    }

    private static SerialDefinition Deserialize(SerialDefinitionRow row)
        => JsonSerializer.Deserialize<SerialDefinition>(row.PayloadJson, SerialJson.Options)
            ?? throw new JsonException($"Failed to deserialize SerialDefinition for '{row.Name}'.");
}
