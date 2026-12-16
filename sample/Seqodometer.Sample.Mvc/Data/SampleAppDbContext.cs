using Microsoft.EntityFrameworkCore;

namespace Seqodometer.Sample.Mvc.Data;

public sealed class SampleAppDbContext : DbContext
{
    public SampleAppDbContext(DbContextOptions<SampleAppDbContext> options) : base(options) { }

    public DbSet<WorkOrder> WorkOrders => Set<WorkOrder>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        // Attach Seqodometer counter & definition tables onto the host application DbContext
        modelBuilder.ConfigureSeqodometer(databaseProviderName: Database.ProviderName);

        modelBuilder.Entity<WorkOrder>(b =>
        {
            b.ToTable("work_orders");
            b.HasKey(static x => x.Id);
            b.Property(static x => x.OrderNo).HasMaxLength(128).IsRequired();
            b.Property(static x => x.DispenserName).HasMaxLength(64).IsRequired();
            b.Property(static x => x.PlantKey).HasMaxLength(64);
            b.Property(static x => x.MachineKey).HasMaxLength(64);
            b.Property(static x => x.Description).HasMaxLength(256);
            b.HasIndex(static x => x.OrderNo).IsUnique();
        });
    }
}
