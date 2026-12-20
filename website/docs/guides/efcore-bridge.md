---
title: EF Core 橋接與交易共舞
sidebar_position: 4
---

`Seqodometer.EntityFrameworkCore` 讓套件可無縫掛載至宿主系統現有的任意 `DbContext`（單庫或透過 `ISeqodometerDbContextAccessor<TDbContext>` 拆庫），同時保證與業務單據具備完整的交易原子性。

## 一、在 `DbContext` 掛載模型

在宿主 `DbContext.OnModelCreating` 呼叫一行擴充方法（不需要傳入 `databaseProviderName` 也能跨所有主流關聯式資料庫運作）：

```csharp
public class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<WorkOrder> WorkOrders => Set<WorkOrder>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ConfigureSeqodometer();
    }
}
```

可選透過 `SeqodometerEfCoreOptions` 調整表名、Schema 或停用其中一張表：

```csharp
modelBuilder.ConfigureSeqodometer(ef =>
{
    ef.Schema = "seq";
    ef.CounterTableName = "app_counters";
    ef.DefinitionTableName = "app_definitions";
});
```

## 二、註冊倉儲橋接

```csharp
builder.Services.AddDbContext<AppDbContext>(opt =>
    opt.UseNpgsql(connectionString));

builder.Services.AddSeqodometer(...)
    .AddSeqodometerEntityFrameworkCore<AppDbContext>();
```

若為無 DI 容器環境，亦可直接傳入 `DbContext` 實例：

```csharp
var runtime = SeqodometerRuntime.Create(o => o
    .UseCounterRepository(new EfCoreSequenceCounterRepository<AppDbContext>(db))
    .UseDefinitionRepository(new EfCoreSerialDefinitionRepository<AppDbContext>(db)));
```

## 三、設計亮點：四大工程保證

1. **完全不污染外部 `ChangeTracker`**
   - 過去若倉儲共用同一個 `DbContext` 又呼叫 `db.SaveChangesAsync()`，會意外把外部呼叫方尚未填完欄位的 `Added` 業務實體一併提前寫入資料庫。
   - 現已全面改採 `AsNoTracking()` 查詢、`ExecuteUpdateAsync` / `ExecuteDeleteAsync` 與直接參數化 `INSERT`，在整個 `NextAsync`、`SaveAsync` 與 `DeleteAsync` 期間**完全不呼叫共用 `DbContext.SaveChangesAsync()`**。

2. **全資料庫可移植的非過濾複合唯一索引**
   - 不依賴 SQL Server / PostgreSQL / SQLite 的 `HasFilter("... IS NULL")` 語法，而是額外對可為 `null` 的隔離欄位建立非空正規化索引鍵（`scope_key` 與 `period_key`，例如將 `null`、空字串 `""` 與 `"_"` 明確區分為 `""`、`"s:"`、`"s:_"`）。
   - 支援 SQLite、SQL Server、PostgreSQL、MySQL、MariaDB 與 Oracle 的標準複合唯一索引 `ux_seqodometer_counters_snp` 與 `ux_seqodometer_definitions_sn`。

3. **Savepoint 懶建列 ＋ 精準唯一鍵重試**
   - 初次建列遭遇高併發唯一鍵碰撞時，僅針對真正的唯一約束錯誤碼（PostgreSQL `23505`、SQL Server `2601`/`2627`、MySQL `1062`、SQLite `2067`/`1555`、Oracle `1`）回滾該筆 Savepoint 並樂觀重試。
   - 若遇到觸發器中止、缺少資料表或 `NOT NULL` / `CHECK` 錯誤，會立即向上拋出原始 `DbException`，不再被吞掉誤判為並發重試超限。

4. **外層交易回滾自動收回序號**
   - `ExecuteUpdateAsync` 與參數化 `INSERT` 皆會自動加入 `db.Database.CurrentTransaction`；業務端拋錯回滾交易時，計數器遞增會隨同交易撤銷，下一筆重新取號絕不產生空洞。
