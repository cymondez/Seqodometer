---
title: 組態設定（C 層）與 DI 註冊進階
sidebar_position: 5
---

`Seqodometer.Extensions.DependencyInjection` 提供對 `IConfiguration` 的無縫橋接與高度模組化的 DI 註冊 API。

## `appsettings.json` 外部定義（C 層）

預設讀取組態區段 `Seqodometer:Dispensers`（可透過 `.ConfigureOptions(c => c.ConfigurationSectionPath = "...")` 變更），支援結構化區段與內嵌 JSON 字串兩種寫法：

```json
{
  "Seqodometer": {
    "Dispensers": {
      "shipment": {
        "displayName": "出貨單",
        "period": "month",
        "segments": [
          { "type": "date", "format": "yyyyMM" },
          { "type": "literal", "text": "-" },
          { "type": "disk", "kind": "digit" },
          { "type": "disk", "kind": "digit" },
          { "type": "disk", "kind": "digit" },
          { "type": "disk", "kind": "digit" }
        ]
      },
      "receipt": {
        "displayName": "收貨單",
        "segments": [
          { "type": "literal", "text": "RCP-" },
          { "type": "date", "format": "yyyyMMdd" },
          { "type": "literal", "text": "-" },
          { "type": "disk", "kind": "digit" },
          { "type": "disk", "kind": "digit" }
        ]
      }
    }
  }
}
```

### 型別安全純量與連續陣列防護

`ConfigurationSerialDefinitionSource` 具備兩項組態解析安全機制：

1. **避免字面值被誤轉布林**：只有目標屬性為 `inKey` 時，才將組態字串 `"true"` / `"false"` 解析為 JSON 布林；若您的 `LiteralSegment.Text` 或自訂盤符號內容剛好是文字 `"true"` / `"false"`，依然會原樣保留為字串。
2. **拒絕跳號陣列索引**：只有嚴格從 `0` 遞增至 `N - 1` 無缺口的數字子鍵才會轉為 JSON 陣列；若組態覆寫誤留下 `segments:0` 與 `segments:2` 而漏了 `1`，反序列化會明確拋出 `JsonException`，而非靜默產生錯位清單。

## 多模組重複呼叫 `AddSeqodometer(...)`

大型系統常依領域模組分拆多處呼叫 `services.AddSeqodometer(...)`：

```csharp
// 訂單模組
services.AddSeqodometer(o => o
    .ConfigureOptions(c => c.ConfigurationSectionPath = "Billing:Serials")
    .DefineSequence("invoice", "INV-{seq:6}")
    .AddCodeSet("site", "站點", new SerialCodeSetMember("tw", "TW")));

// 製造模組
services.AddSeqodometer(o => o
    .DefineSequence("lot", "LOT-{yyyy}-{seq:4}")
    .AddContextValue<MachineValueSource>("machine", "機器代號"));
```

所有透過多次呼叫註冊的靜態序列（`DefineSequence`）、預設發號機（`DefineDispenser`）與值來源（`AddCodeSet` / `AddContextValue`）都會**安全合併保留**，且後呼叫若未重設 `ConfigurationSectionPath` 也不會把先前模組設定覆寫回預設值。

## 具體型別轉發與工廠／實例多載

`UseClock`、`UseScopeAccessor` 與 `UseDistributedLock` 均提供三種註冊多載，並支援透過具體型別解析為同一執行個體：

```csharp
// 註冊 DemoClock 並同時轉發 ISerialClock -> 同一單例
builder.Services.AddSeqodometer(o => o
    .UseClock<DemoClock>(ServiceLifetime.Singleton)
    .UseScopeAccessor<HttpHeaderScopeAccessor>(ServiceLifetime.Scoped)
    .UseDistributedLock<PostgresAdvisoryLock>(
        opts => opts.RequireDistributedLock = true,
        ServiceLifetime.Scoped));
```

因此 MVC Controller 或服務端直接注入具體型別 `DemoClock`（例如切換示範日期）與 Seqodometer 內部解析 `ISerialClock`，都會取得同一個執行個體。亦支援傳入工廠委派 `Func<IServiceProvider, ISerialClock>` 或直接傳入單例實例。
