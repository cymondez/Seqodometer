---
slug: /
title: Seqodometer 概覽
sidebar_position: 1
---

**Seqodometer** 是專為 `.NET 10`（`net10.0`）打造的高併發、無狀態混合基數里程表發號機與流水號產生引擎，核心零綁定任何 ORM、分散式鎖供應商或 DI 容器。

## 雙軌設計理念

針對不同單據與系統複雜度，Seqodometer 提供兩套互補且共用底層原子計數倉儲的產生門面：

| 門面介面 | 適用情境 | 規則定義來源 | 重設與進位方式 |
| :--- | :--- | :--- | :--- |
| `ISerialDispenser`（透過 `ISerialDispenserFactory` 取得） | 工單、訂單、出貨單等需跨層覆蓋、欄位分桶或動態組態編排之單據 | 四階定義解析（`S → G → C → D`） | 混合基數里程表（數字 `0-9` × 英文 `A-Z` × 自訂多字元盤） |
| `ISequenceCodeGenerator` | 會員號、簡短固定樣板序號，不需後台介面編輯 | 程式碼啟動時宣告（`DefineSequence` / `ConfigureSequence`） | 10 進位補零序號（支援自動擴寬 `Widen` 或超限拋錯 `Throw`） |

## 四大核心保證

1. **零依賴汙染核心**：`Seqodometer.Abstractions` 與 `Seqodometer` 僅依賴 `.NET 10` BCL 與 `System.Text.Json`，可直接在純 C# 環境透過 `SeqodometerRuntime.Create(...)` 啟動。
2. **確定性雙射里程表**：每個發號範本編譯為不可變、執行緒安全的 `SerialTemplate`，以 `StructureHash` 隔離不影響計數結構的文字格式微調。
3. **共用資料庫交易原子性**：搭配 [EF Core 橋接套件](./guides/efcore-bridge.md) 時，取號寫入與業務單據共享同一 `DbTransaction` 且不干擾外部 `ChangeTracker`；外層交易 `Rollback` 即同步收回序號，絕不跳號。
4. **叢集安全防護**：所有非原生原子倉儲的遞增與定義異動皆受 `IDistributedLock` 保護，並可開啟 `RequireDistributedLock = true` 於啟動期阻擋單機鎖誤用於叢集環境。

## 套件組態總覽

| NuGet 套件 | 外部依賴 | 核心定位 |
| :--- | :--- | :--- |
| `Seqodometer.Abstractions` | 無 | 窄介面埠、領域模型、多型 JSON 轉換器與結構化例外 |
| `Seqodometer` | 僅依賴 `Abstractions` | 混合基數引擎、四階解析器、防抖單機鎖與純 C# Runtime |
| `Seqodometer.Extensions.DependencyInjection` | `Microsoft.Extensions.*` | `AddSeqodometer` 組合建構器、`IConfiguration` 來源與 Options 驗證 |
| `Seqodometer.EntityFrameworkCore` | `Microsoft.EntityFrameworkCore.Relational` | 無追蹤 SQL 寫入計數／定義倉儲與通用非過濾唯一索引 |

## 下一步

- 前往 [安裝套件](./getting-started/installation.md) 選擇適合您專案的 NuGet 組合。
- 依照 [快速開始](./getting-started/quick-start.md) 在 5 分鐘內發出第一組流水號。
- 閱讀 [分層架構總覽](./architecture/overview.md) 檢視四套件依賴圖與擴充邊界。
