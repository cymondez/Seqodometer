using System.ComponentModel.DataAnnotations;
using System.Data.Common;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Seqodometer.EntityFrameworkCore.Tests;

internal sealed class TestOrder
{
    public long Id { get; set; }

    [Required]
    public string OrderNo { get; set; } = null!;

    public string Title { get; set; } = string.Empty;
}

internal sealed class SharedBusinessDbContext : DbContext
{
    public SharedBusinessDbContext(DbContextOptions<SharedBusinessDbContext> options) : base(options) { }

    public DbSet<TestOrder> Orders => Set<TestOrder>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<TestOrder>(b =>
        {
            b.HasKey(static e => e.Id);
            b.Property(static e => e.OrderNo).IsRequired();
        });

        // Deliberately omit databaseProviderName to verify portable non-filtered unique indexes
        modelBuilder.ConfigureSeqodometer();
    }
}

public sealed class EfCoreDefectRegressionTests : IAsyncLifetime
{
    private readonly string _dbPath = Path.Combine(Path.GetTempPath(), $"seqodometer-reg-{Guid.NewGuid():N}.db");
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
    public async Task Counter_And_Definition_Repositories_Should_Not_Flush_Unrelated_Pending_Entities_In_Shared_DbContext()
    {
        var services = new ServiceCollection();
        services.AddDbContext<SharedBusinessDbContext>(opt => opt.UseSqlite(ConnectionString));
        services.AddSeqodometer(o => o
            .DefineDispenser(new SerialDefinition
            {
                Name = "wo",
                Segments = [new LiteralSegment("WO-"), DiskSegment.Digit, DiskSegment.Digit],
                Start = "01",
            }))
            .AddSeqodometerEntityFrameworkCore<SharedBusinessDbContext>();

        await using var sp = services.BuildServiceProvider();

        await using (var scope = sp.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<SharedBusinessDbContext>();
            await using var tx = await db.Database.BeginTransactionAsync();

            // Add unready business entity (OrderNo is still null / non-nullable DB constraint) BEFORE NextAsync()
            var pendingOrder = new TestOrder { OrderNo = null!, Title = "pending before numbering" };
            db.Orders.Add(pendingOrder);

            var disp = await scope.ServiceProvider.GetRequiredService<ISerialDispenserFactory>().GetAsync("wo");
            var issuedNo = await disp.NextAsync();
            Assert.Equal("WO-01", issuedNo);
            Assert.Equal(EntityState.Added, db.Entry(pendingOrder).State);

            // Manager SaveAsync & DeleteAsync must also leave unready pending entities untouched
            var pendingOrder2 = new TestOrder { OrderNo = null!, Title = "pending during def ops" };
            db.Orders.Add(pendingOrder2);

            var mgr = scope.ServiceProvider.GetRequiredService<ISerialDispenserManager>();
            await mgr.SaveAsync(new SerialDefinition
            {
                Name = "tmp-def",
                Segments = [new LiteralSegment("T-"), DiskSegment.Digit],
            });
            Assert.True(await mgr.DeleteAsync("tmp-def") == SerialDeleteOutcome.Deleted);
            Assert.Equal(EntityState.Added, db.Entry(pendingOrder2).State);

            pendingOrder.OrderNo = issuedNo;
            pendingOrder2.OrderNo = "MANUAL-1";
            await db.SaveChangesAsync();
            await tx.CommitAsync();
        }

        await using (var verifyDb = CreateDbContext())
        {
            var saved = await verifyDb.Orders.OrderBy(static o => o.Id).ToListAsync();
            Assert.Equal(2, saved.Count);
            Assert.Equal("WO-01", saved[0].OrderNo);
        }
    }

    [Fact]
    public async Task Counter_Insert_NonUnique_DbException_Should_Not_Be_Swallowed_Into_Retry_Exhaustion()
    {
        await using var db = CreateDbContext();
        await db.Database.ExecuteSqlRawAsync(
            "CREATE TRIGGER tr_block_counter_insert BEFORE INSERT ON seqodometer_counters BEGIN SELECT RAISE(ABORT, 'non-unique constraint test'); END;");

        var repo = new EfCoreSequenceCounterRepository<SharedBusinessDbContext>(db);
        await Assert.ThrowsAnyAsync<DbException>(() => repo.TryNextAsync(new SequenceCounterKey("k1")));
    }

    [Fact]
    public async Task ConfigureSeqodometer_Should_Use_Portable_NonFiltered_Unique_Indexes_And_Isolate_Null_Empty_Underscore_Scopes()
    {
        await using var db = CreateDbContext();

        var counterEntity = db.Model.FindEntityType("Seqodometer.SequenceCounterRow");
        var defEntity = db.Model.FindEntityType("Seqodometer.SerialDefinitionRow");
        Assert.NotNull(counterEntity);
        Assert.NotNull(defEntity);

        var counterIndexes = counterEntity.GetIndexes().ToArray();
        var defIndexes = defEntity.GetIndexes().ToArray();
        Assert.Single(counterIndexes);
        Assert.Single(defIndexes);
        Assert.True(counterIndexes[0].IsUnique);
        Assert.True(defIndexes[0].IsUnique);
        Assert.Null(counterIndexes[0].GetFilter());
        Assert.Null(defIndexes[0].GetFilter());

        var counters = new EfCoreSequenceCounterRepository<SharedBusinessDbContext>(db);
        var defs = new EfCoreSerialDefinitionRepository<SharedBusinessDbContext>(db);

        // Counter isolation across null, "", and "_"
        Assert.Equal(1L, await counters.TryNextAsync(new SequenceCounterKey("k1", null, null)));
        Assert.Equal(1L, await counters.TryNextAsync(new SequenceCounterKey("k1", null, "")));
        Assert.Equal(1L, await counters.TryNextAsync(new SequenceCounterKey("k1", null, "_")));
        Assert.Equal(2L, await counters.TryNextAsync(new SequenceCounterKey("k1", null, "")));

        // Definition isolation across null, "", and "_"
        var defBase = new SerialDefinition { Name = "doc", Segments = [DiskSegment.Digit] };
        await defs.SaveAsync(defBase with { DisplayName = "Global" }, scope: null);
        await defs.SaveAsync(defBase with { DisplayName = "Empty" }, scope: "");
        await defs.SaveAsync(defBase with { DisplayName = "Underscore" }, scope: "_");

        Assert.Equal("Global", (await defs.FindAsync("doc", null))?.DisplayName);
        Assert.Equal("Empty", (await defs.FindAsync("doc", ""))?.DisplayName);
        Assert.Equal("Underscore", (await defs.FindAsync("doc", "_"))?.DisplayName);
    }

    private SharedBusinessDbContext CreateDbContext()
    {
        var opts = new DbContextOptionsBuilder<SharedBusinessDbContext>()
            .UseSqlite(ConnectionString)
            .Options;
        return new SharedBusinessDbContext(opts);
    }
}
