using Microsoft.EntityFrameworkCore;

namespace Seqodometer;

/// <summary>依資料表用途解析對應 <typeparamref name="TDbContext"/> 實例的路由存取器介面。</summary>
/// <typeparam name="TDbContext">宿主應用的標準 EF Core <see cref="DbContext"/> 型別。</typeparam>
public interface ISeqodometerDbContextAccessor<TDbContext>
    where TDbContext : DbContext
{
    /// <summary>取得用於指定用途的 <typeparamref name="TDbContext"/> 實例。</summary>
    /// <param name="kind">資料表用途種類。</param>
    /// <param name="ct">取消權杖。</param>
    /// <returns>可用的 <typeparamref name="TDbContext"/> 實例。</returns>
    ValueTask<TDbContext> GetDbContextAsync(SeqodometerDbKind kind, CancellationToken ct = default);
}
