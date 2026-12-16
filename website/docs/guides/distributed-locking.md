---
title: 分散式鎖與跨實例原子性
sidebar_position: 3
---

Seqodometer 把整個發號生命週期明確切割為「單次時鐘快照與結構合成 → 臨界區計數取得 → 本地雙射渲染」，確保只有「取得當期遞增序號」與「定義保存」需要鎖或儲存原子性。

## 取號協調時序圖

```mermaid
sequenceDiagram
    autonumber
    participant App as 呼叫端（同一 DbTransaction）
    participant Disp as SerialDispenser
    participant Clock as ISerialClock
    participant Lock as IDistributedLock
    participant Repo as ISequenceCounterRepository

    App->>Disp: NextAsync(inputs)
    Disp->>Clock: GetNowAsync()（單次時間快照）
    Disp->>Disp: 解析 FieldSegment 並計算 CounterName & Period
    alt Repo.IsNativelyAtomic == true（例如 Redis Lua / Postgres ON CONFLICT RETURNING）
        Disp->>Repo: TryNextAsync(key, maxValue)
    else Repo.IsNativelyAtomic == false（例如 EF Core CAS）
        Disp->>Lock: TryAcquireAsync(CounterLockKey)
        Disp->>Repo: TryNextAsync(key, maxValue)
        Lock-->>Disp: DisposeAsync() 釋放互斥鎖
    end
    Repo-->>Disp: 回傳 1-based ordinal（或上限已滿回傳 null）
    Disp->>Disp: 混合基數渲染最終單號（純 CPU 本地雙射）
    Disp-->>App: "20261106-TPE-M07-A001"
```

## 單機預設鎖與記憶體自動回收

核心預設的 `LocalDistributedLock` 以資源鍵管理內部互斥 `SemaphoreSlim`，並透過引用計數機制：

- 最後一個持有者或等待者釋放鎖時，立即將該資源鍵從內部字典移除並 `Dispose()` 該 `SemaphoreSlim`。
- 即使發號機啟用「每日重編」與多維度 `InKey` 動態分桶，長時間運行的服務也不會無限累積閒置鎖物件。

## 多實例 / 叢集部署必開安全護欄

單機 `LocalDistributedLock` 無法跨越 Docker / Kubernetes 多個 Pod 實例互斥。當您需要多節點併發安全時：

```csharp
builder.Services.AddSeqodometer(o => o
    .UseDistributedLock<MyRedisDistributedLock>(lockOpts =>
    {
        lockOpts.KeyPrefix = "prod:";
        lockOpts.AcquireTimeout = TimeSpan.FromSeconds(5);
        lockOpts.RequireDistributedLock = true; // 若誤留預設單機鎖，啟動立刻失敗
    }));
```

- `SeqodometerLockingOptionsPostConfigure` 內部透過 `IServiceScopeFactory` 解析 `IDistributedLock`，因此即使您將自訂鎖註冊為 **`ServiceLifetime.Scoped`**（例如利用共用 `DbContext` 執行 PostgreSQL `pg_advisory_xact_lock`），在啟用 `ValidateScopes` 與 `ValidateOnBuild` 時亦不會發生 Captive Dependency 啟動錯誤。

## 可防撞之單射鎖鍵格式

`DistributedLockGuard` 對鎖鍵採用前綴＋長度顯式編碼，保證 `scope = null` 與實際字面字串 `"_"` 絕不互相撞鎖：

- 計數鎖：`{Prefix}cnt:{g | s:len:scope}:{nameLen}:{name}:{n | p:period}`
- 定義鎖：`{Prefix}def:{g | s:len:scope}:{nameLen}:{name}`

## 相容的分散式鎖適配器建議

| 基礎設施 | 建議套件 | `IDistributedLock` 實作要點 |
| :--- | :--- | :--- |
| **Redis** | `DistributedLock.Redis` / `RedLockNet.SERedis` / `StackExchange.Redis` | 搭配 `IServiceProvider` 與 Lua 鎖租期續約 |
| **PostgreSQL** | `DistributedLock.Postgres` 或 Npgsql Advisory Lock | 可直接註冊為 `Scoped`，與交易共用連線鎖定 |
| **SQL Server** | `DistributedLock.SqlServer`（`sp_getapplock`） | 交易層或連線層應用程式鎖定 |
| **MySQL / MariaDB** | `DistributedLock.MySql`（`GET_LOCK`） | 以具名連線鎖序列化臨界區 |
| **Azure Storage** | `DistributedLock.Azure`（Blob Lease） | 適合雲端無獨立快取叢集環境 |

:::tip 原生原子儲存快車道（`IsNativelyAtomic => true`）
若您的自訂計數器倉儲本身就在單一伺服器指令內完成上限檢查與遞增（例如 Redis Lua Script 或 PostgreSQL `INSERT ... ON CONFLICT DO UPDATE ... RETURNING`），只要覆寫 `IsNativelyAtomic => true`，核心在 `NextAsync` 階段會自動略過外部鎖來回（`SaveAsync` / `DeleteAsync` 仍維持分散式鎖保護）。
:::
