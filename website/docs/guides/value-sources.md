---
title: 欄位值來源與情境取值
sidebar_position: 2
---

`FieldSegment(Source, InKey)` 讓發號機能在執行期帶入業務代碼（如廠別、機台代號、單據類型），並可選擇是否依該值各自獨立計數（`InKey = true`）。

## 靜態代碼集（CodeSet）

適合列舉值或成員極少變動的系統代碼，支援兩種註冊方式：

```csharp
// 1. 明確條列（支援 Key / Text / DisplayName 分離）
builder.Services.AddSeqodometer(o => o
    .AddCodeSet("plant", "廠別",
        new SerialCodeSetMember("tpe", "TPE", "台北廠"),
        new SerialCodeSetMember("txg", "TXG", "台中廠"),
        new SerialCodeSetMember("khh", "KHH", "高雄廠"))

// 2. 強型別 Enum 自動映射
    .AddCodeSet<OrderType>("order-type", "單據類型", t => t switch
    {
        OrderType.Sale => "S",
        OrderType.Return => "R",
        _ => "X",
    }));
```

## 動態情境值來源（`IContextValueSource`）

當候選值來自資料庫、主機狀態或執行環境（如設備清單）時，實作 `IContextValueSource`（若管理介面需要下拉查詢，額外實作 `IListableContextValueSource`）：

```csharp
public sealed class MachineValueSource(AppDbContext db) : IListableContextValueSource
{
    public async Task<SerialValue> ResolveAsync(SerialValueContext context, CancellationToken ct = default)
    {
        // 取號當下可讀取 inputs 字典（不区分大小寫，亦支援 Enum / Guid / JsonElement 轉型）
        var machineKey = context.GetRequiredInput<string>();
        var machine = await db.Machines.AsNoTracking()
            .FirstOrDefaultAsync(x => x.Code == machineKey, ct)
            ?? throw new SeqodometerException($"找不到機器 '{machineKey}'");

        // Key 參與 InKey 分桶雜湊，Text 印製於實際單號
        return new SerialValue(machine.Code, machine.PrintCode);
    }

    public async Task<SerialValueListResult> ListAsync(SerialValueQuery query, CancellationToken ct = default)
    {
        var q = db.Machines.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(query.Keyword))
        {
            var kw = query.Keyword.Trim();
            q = q.Where(m => m.Code.Contains(kw) || m.Name.Contains(kw));
        }

        var total = await q.CountAsync(ct);
        var items = await q.OrderBy(m => m.Code)
            .Skip(Math.Max(0, query.Skip))
            .Take(Math.Clamp(query.Take, 1, SerialValueQuery.MaxTake))
            .Select(m => new SerialValueOption(m.Code, m.PrintCode, m.Name))
            .ToListAsync(ct);

        return new SerialValueListResult(items, total);
    }
}
```

> 在 DI 容器下，`AddContextValue<MachineValueSource>("machine", "機器代號")` 會將來源註冊為 **`Scoped`** 生命週期，可安全透過建構子注入 `DbContext` 或 `IHttpContextAccessor`，絕無 Captive Dependency 風險。

## 管理預覽時的取值策略

呼叫 `ISerialDispenserManager.ValidateAsync(...)` 產生前三號樣式預覽時：

- **靜態代碼集（`CodeSet`）**：固定取第一個成員的印製代碼（例如 `TPE`）渲染範例。
- **動態情境值（`ContextValue`）**：固定以來源顯示名稱（例如 `機器代號`）作為佔位範例，**不會呼叫 `ListAsync`**，避免設定精靈在預覽階段對即時設備或外部系統發起非預期查詢。
