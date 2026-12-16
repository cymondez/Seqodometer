using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Seqodometer;

/// <summary>基於 EF Core 的發號機定義倉儲實作。</summary>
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
        var row = await db.Set<SerialDefinitionRow>()
            .AsNoTracking()
            .FirstOrDefaultAsync(
                r => (scope == null ? r.Scope == null : r.Scope == scope) && r.Name == name,
                ct)
            .ConfigureAwait(false);

        return row is null ? null : Deserialize(row);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<SerialDefinition>> GetListAsync(string? scope = null, CancellationToken ct = default)
    {
        var db = await _accessor.GetDbContextAsync(SeqodometerDbKind.Definition, ct).ConfigureAwait(false);
        var rows = await db.Set<SerialDefinitionRow>()
            .AsNoTracking()
            .Where(r => scope == null ? r.Scope == null : r.Scope == scope)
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
        var set = db.Set<SerialDefinitionRow>();
        var name = definition.Name;
        var json = JsonSerializer.Serialize(definition, SerialJson.Options);
        var now = _timeProvider.GetUtcNow();

        for (var attempt = 0; attempt < 2; attempt++)
        {
            var existing = await set.FirstOrDefaultAsync(
                r => (scope == null ? r.Scope == null : r.Scope == scope) && r.Name == name,
                ct).ConfigureAwait(false);

            if (existing is not null)
            {
                existing.PayloadJson = json;
                existing.UpdatedAtUtc = now;
                await db.SaveChangesAsync(ct).ConfigureAwait(false);
                return;
            }

            var newRow = new SerialDefinitionRow
            {
                Scope = scope,
                Name = name,
                PayloadJson = json,
                UpdatedAtUtc = now,
            };

            var tx = db.Database.CurrentTransaction;
            string? savepointName = null;
            if (tx is not null && tx.SupportsSavepoints)
            {
                savepointName = $"seq_def_{Guid.NewGuid():N}";
                await tx.CreateSavepointAsync(savepointName, ct).ConfigureAwait(false);
            }

            set.Add(newRow);
            try
            {
                await db.SaveChangesAsync(ct).ConfigureAwait(false);
                return;
            }
            catch (DbUpdateException) when (attempt == 0)
            {
                if (savepointName is not null && tx is not null)
                {
                    await tx.RollbackToSavepointAsync(savepointName, ct).ConfigureAwait(false);
                }

                db.Entry(newRow).State = EntityState.Detached;
            }
        }
    }

    /// <inheritdoc />
    public async Task<bool> DeleteAsync(string name, string? scope = null, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        var db = await _accessor.GetDbContextAsync(SeqodometerDbKind.Definition, ct).ConfigureAwait(false);
        var set = db.Set<SerialDefinitionRow>();

        var existing = await set.FirstOrDefaultAsync(
            r => (scope == null ? r.Scope == null : r.Scope == scope) && r.Name == name,
            ct).ConfigureAwait(false);

        if (existing is null)
        {
            return false;
        }

        set.Remove(existing);
        await db.SaveChangesAsync(ct).ConfigureAwait(false);
        return true;
    }

    private static SerialDefinition Deserialize(SerialDefinitionRow row)
        => JsonSerializer.Deserialize<SerialDefinition>(row.PayloadJson, SerialJson.Options)
            ?? throw new JsonException($"Failed to deserialize SerialDefinition for '{row.Name}'.");
}
