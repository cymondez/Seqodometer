---
title: 分層套件架構總覽
sidebar_position: 1
---

Seqodometer 嚴格採取**依賴反轉（DIP）與窄埠隔離（Narrow Ports）**設計：核心引擎只面向精簡行為介面，完全不認識 Entity Framework Core、Redis、檔案設定檔或特定 DI 容器實作細節。

## 四套件相依拓撲

```mermaid
flowchart TD
    ABS["Seqodometer.Abstractions<br/>(領域模型 · 窄介面埠 · JSON 多型轉換)"]
    CORE["Seqodometer<br/>(里程表引擎 · 四階解析 · 防抖單機鎖 · 純 C# Runtime)"]
    DI["Seqodometer.Extensions.DependencyInjection<br/>(AddSeqodometer · IConfiguration · Scoped 鎖支援)"]
    EF["Seqodometer.EntityFrameworkCore<br/>(無追蹤 SQL 寫入 · 通用唯一索引 · 交易共用)"]
    APP["您的應用程式（ASP.NET Core / Worker / Console）"]

    CORE --> ABS
    DI --> CORE
    DI --> ABS
    EF --> CORE
    EF --> ABS
    APP --> DI
    APP --> EF
    APP -. "或純 C# 無容器直接組裝" .-> CORE
```

- `Seqodometer.Abstractions` 不得依賴任何第三方 NuGet 套件。
- `Seqodometer` 僅依賴 `Seqodometer.Abstractions`，內含完整的測試自動化守門員（`PackageBoundaryTests`）防止反向耦合。
- `Seqodometer.EntityFrameworkCore` 不依賴 `Extensions.DependencyInjection`，因此純 C# 環境亦可直接 `new EfCoreSequenceCounterRepository<TDbContext>(db)` 使用。

## 七大核心隔離埠（Ports）

全部定義於 `Seqodometer.Abstractions` 命名空間 `Seqodometer` 之下：

| 介面 | 單一職責 | 核心預設實作 | 常見外部替換 |
| :--- | :--- | :--- | :--- |
| `ISequenceCounterRepository` | 原子遞增與上限守門 `TryNextAsync`（可宣告 `IsNativelyAtomic`） | `InMemorySequenceCounterRepository` | `EfCoreSequenceCounterRepository<TDbContext>`、Redis Lua 倉儲 |
| `ISerialDefinitionRepository` | `S` / `G` 兩層整棵 `SerialDefinition` 讀寫與刪除 | `InMemorySerialDefinitionRepository`（可配 `CachingSerialDefinitionRepository`） | `EfCoreSerialDefinitionRepository<TDbContext>` |
| `ISerialDefinitionSource` | 唯讀 `C` 層外部／組態發號機定義來源 | `EmptySerialDefinitionSource` / `JsonSerialDefinitionSource` | `ConfigurationSerialDefinitionSource` |
| `IDistributedLock` | 臨界區互斥鎖 `TryAcquireAsync` | `LocalDistributedLock` | Redis / Postgres / SQL Server 分散式鎖適配器 |
| `ISerialClock` | 單次取號時間快照 `GetNowAsync` | `SystemSerialClock` | 自訂業務時區時鐘／測試假時鐘 |
| `ISerialScopeAccessor` | 提供目前操作所屬隔離範疇 `CurrentScope`（單體為 `null`） | `AsyncLocalSerialScopeAccessor` | 依 HTTP Header 或系統內容存取之範疇存取器 |
| `ISerialMessageFormatter` | 將 `SerialValidationError` 轉為多語系人類可讀文字 | `EmbeddedSerialMessageFormatter`（`en` / `zh-Hant`） | 自訂語系或公司規範文案格式器 |
