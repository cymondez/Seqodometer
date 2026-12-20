using System.Reflection;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Seqodometer.EntityFrameworkCore.Tests;

internal sealed class TestAppDbContext : DbContext
{
    public TestAppDbContext(DbContextOptions<TestAppDbContext> options) : base(options) { }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ConfigureSeqodometer(databaseProviderName: Database.ProviderName);
    }
}

public sealed class EfCoreSqliteCounterTests : IAsyncLifetime
{
    private readonly string _dbPath = Path.Combine(Path.GetTempPath(), $"seqodometer-cnt-{Guid.NewGuid():N}.db");
    private string ConnectionString => $"Data Source={_dbPath};Cache=Shared;Pooling=True;Default Timeout=10";

    public async Task InitializeAsync()
    {
        await using var db = CreateDbContext();
        await db.Database.EnsureCreatedAsync();
        await db.Database.ExecuteSqlRawAsync("PRAGMA journal_mode=WAL; PRAGMA busy_timeout=5000;");
    }

    public Task DisposeAsync()
    {
        SqliteConnection.ClearAllPools();
        try
        {
            if (File.Exists(_dbPath)) File.Delete(_dbPath);
            if (File.Exists(_dbPath + "-wal")) File.Delete(_dbPath + "-wal");
            if (File.Exists(_dbPath + "-shm")) File.Delete(_dbPath + "-shm");
        }
        catch (IOException)
        {
            // Ignore transient cleanup file lock on Windows runner exit
        }
        return Task.CompletedTask;
    }

    [Fact]
    public void EntityFrameworkCore_Assembly_Should_Not_Expose_Internal_Rows_Or_Depend_On_Di_Package()
    {
        var asm = typeof(EfCoreSequenceCounterRepository<>).Assembly;

        Assert.DoesNotContain(
            asm.GetReferencedAssemblies(),
            r => string.Equals(r.Name, "Seqodometer.Extensions.DependencyInjection", StringComparison.Ordinal));

        var exportedNames = asm.GetExportedTypes().Select(static t => t.Name).ToArray();
        Assert.DoesNotContain("SequenceCounterRow", exportedNames);
        Assert.DoesNotContain("SerialDefinitionRow", exportedNames);
    }

    [Fact]
    public async Task Null_Scope_And_Null_Period_Uniqueness_Should_Be_Enforced_And_Isolated()
    {
        await using var db = CreateDbContext();
        var repo = new EfCoreSequenceCounterRepository<TestAppDbContext>(db);

        var kNullBoth = new SequenceCounterKey("k1", Period: null, Scope: null);
        var kNullScope = new SequenceCounterKey("k1", Period: "2026", Scope: null);
        var kNullPeriod = new SequenceCounterKey("k1", Period: null, Scope: "t1");
        var kFull = new SequenceCounterKey("k1", Period: "2026", Scope: "t1");

        Assert.Equal(1L, await repo.TryNextAsync(kNullBoth));
        Assert.Equal(2L, await repo.TryNextAsync(kNullBoth));
        Assert.Equal(1L, await repo.TryNextAsync(kNullScope));
        Assert.Equal(1L, await repo.TryNextAsync(kNullPeriod));
        Assert.Equal(1L, await repo.TryNextAsync(kFull));

        // Exhaustion gate does not consume counter
        Assert.Null(await repo.TryNextAsync(kNullBoth, maxValue: 2));
        Assert.Equal(3L, await repo.TryNextAsync(kNullBoth, maxValue: 5));
    }

    [Fact]
    public async Task Parallel_24_Workers_Should_Issue_Contiguous_Unique_Numbers_Without_Duplicates_Or_Gaps()
    {
        var services = new ServiceCollection();
        services.AddDbContext<TestAppDbContext>(opt => opt.UseSqlite(ConnectionString));
        services.AddSeqodometer(o => o
            .DefineSequence("parallel-seq", "P-{seq:4}"))
            .AddSeqodometerEntityFrameworkCore<TestAppDbContext>();

        await using var sp = services.BuildServiceProvider();

        var gate = new SemaphoreSlim(0);
        var tasks = Enumerable.Range(0, 24).Select(async _ =>
        {
            await gate.WaitAsync();
            await using var scope = sp.CreateAsyncScope();
            var gen = scope.ServiceProvider.GetRequiredService<ISequenceCodeGenerator>();
            return await gen.NextAsync("parallel-seq");
        }).ToArray();

        gate.Release(24);
        var results = await Task.WhenAll(tasks);

        Assert.Equal(24, results.Distinct(StringComparer.Ordinal).Count());
        Assert.Equal(
            Enumerable.Range(1, 24).Select(static i => $"P-{i:D4}").ToArray(),
            results.OrderBy(static s => s, StringComparer.Ordinal).ToArray());
    }

    private TestAppDbContext CreateDbContext()
    {
        var opts = new DbContextOptionsBuilder<TestAppDbContext>()
            .UseSqlite(ConnectionString)
            .Options;
        return new TestAppDbContext(opts);
    }
}
