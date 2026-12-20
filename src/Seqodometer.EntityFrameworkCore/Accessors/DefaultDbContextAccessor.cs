using Microsoft.EntityFrameworkCore;

namespace Seqodometer;

/// <summary>預設單庫 <see cref="ISeqodometerDbContextAccessor{TDbContext}"/> 實作。</summary>
/// <typeparam name="TDbContext">宿主應用的 <see cref="DbContext"/> 型別。</typeparam>
public sealed class DefaultDbContextAccessor<TDbContext> : ISeqodometerDbContextAccessor<TDbContext>
    where TDbContext : DbContext
{
    private readonly TDbContext _dbContext;

    /// <summary>建立直接包裹指定 <typeparamref name="TDbContext"/> 的存取器。</summary>
    /// <param name="dbContext">資料庫上下文實例。</param>
    public DefaultDbContextAccessor(TDbContext dbContext)
    {
        _dbContext = dbContext ?? throw new ArgumentNullException(nameof(dbContext));
    }

    /// <inheritdoc />
    public ValueTask<TDbContext> GetDbContextAsync(SeqodometerDbKind kind, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        return ValueTask.FromResult(_dbContext);
    }
}
