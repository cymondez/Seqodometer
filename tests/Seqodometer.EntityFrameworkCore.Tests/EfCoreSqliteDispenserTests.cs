using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Seqodometer.EntityFrameworkCore.Tests;

internal sealed class CustomTableDbContext : DbContext
{
    public CustomTableDbContext(DbContextOptions<CustomTableDbContext> options) : base(options) { }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ConfigureSeqodometer(ef =>
        {
            ef.CounterTableName = "custom_counters";
            ef.DefinitionTableName = "custom_definitions";
        }, Database.ProviderName);
    }
}

public sealed class EfCoreSqliteDispenserTests : IAsyncLifetime
{
    private readonly string _dbPath = Path.Combine(Path.GetTempPath(), $"seqodometer-disp-{Guid.NewGuid():N}.db");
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
        }
        return Task.CompletedTask;
    }

    [Fact]
    public async Task Pure_CSharp_EfCore_Bridge_Should_Support_MultiScope_Override_And_Custom_Tables()
    {
        await using var db = CreateDbContext();
        var scopeAccessor = new AsyncLocalSerialScopeAccessor();

        await using var runtime = SeqodometerRuntime.Create(o => o
            .UseScopeAccessor(scopeAccessor)
            .UseCounterRepository(new EfCoreSequenceCounterRepository<CustomTableDbContext>(db))
            .UseDefinitionRepository(new EfCoreSerialDefinitionRepository<CustomTableDbContext>(db)));

        await runtime.DispenserManager.SaveAsync(new SerialDefinition
        {
            Name = "wo",
            Segments = [new LiteralSegment("G-"), DiskSegment.Digit, DiskSegment.Digit],
            Start = "01",
        });

        using (scopeAccessor.BeginScope("site-b"))
        {
            await runtime.DispenserManager.SaveAsync(new SerialDefinition
            {
                Name = "wo",
                Segments = [new LiteralSegment("B-"), DiskSegment.Alpha, DiskSegment.Digit],
            });

            var dispB = await runtime.DispenserFactory.GetAsync("wo");
            Assert.Equal("B-A0", await dispB.NextAsync());

            Assert.Equal(SerialDeleteOutcome.RevertedToInherited, await runtime.DispenserManager.DeleteAsync("wo"));

            var dispFallback = await runtime.DispenserFactory.GetAsync("wo");
            Assert.Equal("G-01", await dispFallback.NextAsync());
        }
    }

    private CustomTableDbContext CreateDbContext()
    {
        var opts = new DbContextOptionsBuilder<CustomTableDbContext>()
            .UseSqlite(ConnectionString)
            .Options;
        return new CustomTableDbContext(opts);
    }
}
