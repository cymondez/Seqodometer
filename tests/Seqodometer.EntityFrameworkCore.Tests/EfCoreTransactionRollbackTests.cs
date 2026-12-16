using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Seqodometer.EntityFrameworkCore.Tests;

public sealed class EfCoreTransactionRollbackTests : IAsyncLifetime
{
    private readonly string _dbPath = Path.Combine(Path.GetTempPath(), $"seqodometer-tx-{Guid.NewGuid():N}.db");
    private string ConnectionString => $"Data Source={_dbPath};Cache=Shared;Pooling=True;Default Timeout=10";

    public async Task InitializeAsync()
    {
        var opts = new DbContextOptionsBuilder<TestAppDbContext>().UseSqlite(ConnectionString).Options;
        await using var db = new TestAppDbContext(opts);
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
        }
        return Task.CompletedTask;
    }

    [Fact]
    public async Task Rolled_Back_Outer_Transaction_Should_Reclaim_Issued_Numbers_And_Commit_Should_Persist()
    {
        var services = new ServiceCollection();
        services.AddDbContext<TestAppDbContext>(opt => opt.UseSqlite(ConnectionString));
        services.AddSeqodometer(o => o
            .DefineDispenser(new SerialDefinition
            {
                Name = "invoice",
                Segments = [new LiteralSegment("INV-"), DiskSegment.Digit, DiskSegment.Digit],
                Start = "01",
            }))
            .AddSeqodometerEntityFrameworkCore<TestAppDbContext>();

        await using var sp = services.BuildServiceProvider();

        // Scope 1: Issue 1 number and commit cleanly -> INV-01 persisted
        await using (var s1 = sp.CreateAsyncScope())
        {
            var db = s1.ServiceProvider.GetRequiredService<TestAppDbContext>();
            await using var tx = await db.Database.BeginTransactionAsync();
            var disp = await s1.ServiceProvider.GetRequiredService<ISerialDispenserFactory>().GetAsync("invoice");
            Assert.Equal("INV-01", await disp.NextAsync());
            await tx.CommitAsync();
        }

        // Scope 2: Issue INV-02 & INV-03 inside an outer transaction, then ROLL BACK
        await using (var s2 = sp.CreateAsyncScope())
        {
            var db = s2.ServiceProvider.GetRequiredService<TestAppDbContext>();
            await using var tx = await db.Database.BeginTransactionAsync();
            var disp = await s2.ServiceProvider.GetRequiredService<ISerialDispenserFactory>().GetAsync("invoice");
            Assert.Equal("INV-02", await disp.NextAsync());
            Assert.Equal("INV-03", await disp.NextAsync());
            await tx.RollbackAsync();
        }

        // Scope 3: Next caller cleanly re-issues INV-02 without gaps
        await using (var s3 = sp.CreateAsyncScope())
        {
            var disp = await s3.ServiceProvider.GetRequiredService<ISerialDispenserFactory>().GetAsync("invoice");
            Assert.Equal("INV-02", await disp.NextAsync());
        }
    }
}
