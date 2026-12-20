using Microsoft.EntityFrameworkCore;

namespace Seqodometer.Sample.Mvc.Data;

public static class SampleDataSeeder
{
    public static async Task InitializeAsync(IServiceProvider rootServices, CancellationToken ct = default)
    {
        await using var scope = rootServices.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<SampleAppDbContext>();

        var appDataDir = Path.GetDirectoryName(db.Database.GetDbConnection().DataSource);
        if (!string.IsNullOrWhiteSpace(appDataDir))
        {
            Directory.CreateDirectory(appDataDir);
        }

        var newlyCreated = await db.Database.EnsureCreatedAsync(ct);
        await db.Database.ExecuteSqlRawAsync("PRAGMA journal_mode=WAL; PRAGMA busy_timeout=5000;", ct);

        if (!newlyCreated)
        {
            return;
        }

        var manager = scope.ServiceProvider.GetRequiredService<ISerialDispenserManager>();

        // 1. Custom DB definition (shows as 自訂建立 / Own)
        await manager.SaveAsync(new SerialDefinition
        {
            Name = "repair-order",
            DisplayName = "維修單",
            Period = SequencePeriod.Day,
            Segments =
            [
                new LiteralSegment("REP-"),
                new DateSegment("yyyyMMdd"),
                new LiteralSegment("-"),
                DiskSegment.Digit,
                DiskSegment.Digit,
                DiskSegment.Digit,
            ],
        }, ct);

        // 2. DB override over appsettings "receipt" default (shows as 已覆寫預設 / Overridden)
        await manager.SaveAsync(new SerialDefinition
        {
            Name = "receipt",
            DisplayName = "收貨單",
            Period = SequencePeriod.Day,
            Segments =
            [
                new LiteralSegment("RCP-"),
                new DateSegment("yyyyMMdd"),
                new LiteralSegment("-"),
                DiskSegment.Digit,
                DiskSegment.Digit,
                DiskSegment.Digit,
                DiskSegment.Digit,
            ],
        }, ct);

        // Note: "shipment" remains only in appsettings.json (shows as 系統預設 / Inherited),
        // and "work-order" is intentionally omitted so users can create it via the 4-step wizard.
    }
}
