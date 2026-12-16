---
title: 快速開始
sidebar_position: 2
---

import Tabs from '@theme/Tabs';
import TabItem from '@theme/TabItem';

以下分別示範「純 C# 無容器啟動」與「ASP.NET Core DI ＋ EF Core 共享交易」兩種最快上手的方式。

## 方式一：純 C# 啟動（零 DI / 零 ORM）或 ASP.NET Core DI

<Tabs>
  <TabItem value="pure" label="純 C# Runtime" default>

```csharp
using Seqodometer;

await using var runtime = SeqodometerRuntime.Create(o => o
    .ConfigureSequence("member", "M-{yyyy}-{seq:4}")
    .AddCodeSet("plant", "廠別",
        new SerialCodeSetMember("tpe", "TPE", "台北廠"),
        new SerialCodeSetMember("khh", "KHH", "高雄廠"))
    .DefineDispenser(new SerialDefinition
    {
        Name = "work-order",
        DisplayName = "工單",
        Segments =
        [
            new DateSegment("yyyyMMdd"),
            new LiteralSegment("-"),
            new FieldSegment("plant", InKey: true),
            new LiteralSegment("-"),
            DiskSegment.Alpha,
            DiskSegment.Digit,
            DiskSegment.Digit,
        ],
        Start = "A01",
    })
    .UseInMemoryStores());

// 1. 靜態樣板取號
string memberCode = await runtime.CodeGenerator.NextAsync("member");
// -> 例如：M-2026-0001

// 2. 動態混合基數發號機取號
var dispenser = await runtime.DispenserFactory.GetAsync("work-order");
string workOrderNo = await dispenser.NextAsync(new Dictionary<string, object?>
{
    ["plant"] = "tpe",
});
// -> 例如：20261216-TPE-A01
```

  </TabItem>
  <TabItem value="di-ef" label="ASP.NET Core DI + EF Core">

1. 先於您的 `DbContext.OnModelCreating` 掛載 Seqodometer 內部資料表：

```csharp
protected override void OnModelCreating(ModelBuilder modelBuilder)
{
    modelBuilder.ConfigureSeqodometer();
}
```

2. 在 `Program.cs` 註冊服務並接上 EF Core 倉儲橋接：

```csharp
using Microsoft.EntityFrameworkCore;
using Seqodometer;

builder.Services.AddDbContext<AppDbContext>(opt =>
    opt.UseSqlite("Data Source=app.db"));

builder.Services.AddSeqodometer(o => o
    .DefineSequence("member", "M-{yyyy}-{seq:4}")
    .AddCodeSet("plant", "廠別",
        new SerialCodeSetMember("tpe", "TPE", "台北廠"),
        new SerialCodeSetMember("khh", "KHH", "高雄廠"))
    .AddContextValue<MachineValueSource>("machine", "機器代號")
    .UseDefinitionCache(TimeSpan.FromMinutes(2)))
    .AddSeqodometerEntityFrameworkCore<AppDbContext>();
```

3. 在業務交易內正式取號（即使在呼叫 `NextAsync` 前已先把未完成單據加入 `DbContext` 也不會被誤存）：

```csharp
await using var tx = await db.Database.BeginTransactionAsync(ct);

var order = new WorkOrder { Title = "裁切工單" };
db.WorkOrders.Add(order); // 即使 OrderNo 此刻尚未賦值也安全

var dispenser = await dispenserFactory.GetAsync("work-order", ct);
order.OrderNo = await dispenser.NextAsync(new Dictionary<string, object?>
{
    ["plant"] = "tpe",
    ["machine"] = "m-07",
}, ct);

await db.SaveChangesAsync(ct);
await tx.CommitAsync(ct);
```

  </TabItem>
</Tabs>

## 接下來的延伸閱讀

- 了解 [分層架構與隔離介面](../architecture/overview.md)
- 理解 [混合基數里程表與結構雜湊](../architecture/odometer-model.md)
- 查看 [EF Core 橋接套件最佳實務](../guides/efcore-bridge.md)
