# Seqodometer

High-concurrency, stateless mixed-radix odometer dispenser and sequence code generator for `.NET 10` (`net10.0`), engineered with zero storage, ORM, or DI container lock-in.

> **Note:** **Seqodometer** is the modern `.NET 10` successor and recommended replacement for [`cymondez/SerialNumber`](https://github.com/cymondez/SerialNumber).

## Packages

| Package | NuGet Dependencies | Purpose |
| :--- | :--- | :--- |
| `Seqodometer.Abstractions` | None (Pure .NET 10 BCL + `System.Text.Json`) | Narrow behavioral ports (`ISequenceCounterRepository`, `ISerialDefinitionRepository`, `ISerialDefinitionSource`, `IDistributedLock`, `ISerialClock`, `ISerialScopeAccessor`, `IContextValueSource`), domain models, and JSON converters. |
| `Seqodometer` | None (Pure .NET 10 BCL + `System.Text.Json`) | Stateless mixed-radix `SerialTemplate` odometer engine, `SequenceTemplate`, `SerialDefinitionValidator`, 4-tier `S -> G -> C -> D` resolution, `LocalDistributedLock`, `InMemory` stores, bilingual messages (`en` / `zh-Hant`), and container-free `SeqodometerRuntime.Create(...)`. |
| `Seqodometer.Extensions.DependencyInjection` | `Microsoft.Extensions.*` Abstractions & Options | Optional MSDI `AddSeqodometer(...)` fluent builder, `IConfiguration` C-tier source, `IOptions` integration, and startup `RequireDistributedLock` guard. |
| `Seqodometer.EntityFrameworkCore` | `Microsoft.EntityFrameworkCore.Relational` | Optional `DbContext` bridge (`seqodometer_counters`, `seqodometer_definitions`) supporting both DI and manual instantiation, Savepoint lazy creation, `ConcurrencyToken` CAS retries, and provider-aware partial unique indexes. |

## Quick Start (Pure C# — Zero Container)

```csharp
using Seqodometer;

await using var runtime = SeqodometerRuntime.Create(o =>
{
    o.ConfigureSequence("member", "M-{yyyy}-{seq:4}");
    o.AddCodeSet("plant", "Plant Code",
        new SerialCodeSetMember("tpe", "TPE", "Taipei"),
        new SerialCodeSetMember("khh", "KHH", "Kaohsiung"));
    o.DefineDispenser(new SerialDefinition
    {
        Name = "work-order",
        Segments =
        [
            new DateSegment("yyyyMMdd"),
            new LiteralSegment("-"),
            new FieldSegment("plant", InKey: true),
            new LiteralSegment("-"),
            DiskSegment.Alpha,
            DiskSegment.Digit,
            DiskSegment.Digit
        ],
        Start = "A01"
    });
    o.UseInMemoryStores();
});

var code = await runtime.CodeGenerator.NextAsync("member"); // e.g. M-2026-0001
var dispenser = await runtime.DispenserFactory.GetAsync("work-order");
var wo = await dispenser.NextAsync(new Dictionary<string, object?> { ["plant"] = "tpe" });
```

## Quick Start (ASP.NET Core / Generic Host DI)

```csharp
services.AddSeqodometer(o => o
    .DefineSequence("invoice", "INV-{yyyy}{MM}-{seq:5}")
    .AddContextValue<MachineValueSource>("machine", "Machine")
    .UseInMemoryStores());
```

## ASP.NET Core MVC Sample

A full interactive `.NET 10` ASP.NET Core MVC demo (using SQLite + EF Core bridge) is available in [`sample/Seqodometer.Sample.Mvc`](sample/Seqodometer.Sample.Mvc):

```powershell
dotnet run --project sample/Seqodometer.Sample.Mvc
```

It demonstrates configuration/database override resolution (`Custom`, `System Default`, `Overridden`), interactive 4-step dispenser configuration, validation with sample previews, structure-hash impact confirmation, transactional work-order issuance, and transaction rollback reclamation.

## Multi-Instance Atomicity & Compatible Distributed Locks

`Seqodometer` splits issuance into deterministic key synthesis -> linearized `TryNextAsync` -> pure local bijection rendering, and protects non-natively-atomic counter increments and definition writes behind `IDistributedLock`.

- **Default**: `LocalDistributedLock` (in-process `SemaphoreSlim` per key, zero dependencies).
- **Cluster Fail-Fast**: Set `SeqodometerLockingOptions.RequireDistributedLock = true` to reject `LocalDistributedLock` at startup.
- **Native Atomic Bypass**: Repositories implementing single-command atomic check-and-increment (e.g., Redis Lua or PostgreSQL `INSERT ... ON CONFLICT DO UPDATE ... RETURNING`) can override `IsNativelyAtomic => true` to bypass distributed locks cleanly.
- **Recommended Adapters**: `DistributedLock` (`Medallion.Threading`: `DistributedLock.Redis`, `DistributedLock.Postgres`, `DistributedLock.SqlServer`, `DistributedLock.MySql`, `DistributedLock.AzureBlobs`, `DistributedLock.ZooKeeper`), `RedLockNet.SERedis`, or `StackExchange.Redis`.

## Documentation Website (Docusaurus) & Agent Guides

Interactive technical documentation (with Dawn / Dusk themes and Mermaid architecture diagrams) lives under [`website/`](website) and automatically generates [`llms.txt`](/llms.txt), [`llms-full.txt`](/llms-full.txt), and clean Markdown mirrors (`/llms/*.md`) at build time:

```powershell
pnpm --dir website install
pnpm --dir website start
```

- Repository agent instructions: [`AGENTS.md`](AGENTS.md)
- Original architecture design document: [`docs/ARCHITECTURE_PLAN.md`](docs/ARCHITECTURE_PLAN.md)
