---
title: 實作自訂持久化倉儲
sidebar_position: 6
---

若您的專案採用 Dapper、ADO.NET、Redis、MongoDB 或專有微服務儲存 API，只需要實作 `Seqodometer.Abstractions` 內的極簡介面即可完全抽換底層。

## 實作 `ISequenceCounterRepository`

### 模式 A：繼承 `CasSequenceCounterRepositoryBase`（樂觀並發骨架）

適合搭配 SQL `UPDATE ... WHERE value = @expected` 或樂觀鎖儲存體；請記得搭配外部 `IDistributedLock` 使用（`IsNativelyAtomic` 預設為 `false`）：

```csharp
public sealed class DapperSequenceCounterRepository(
    IDbConnection conn,
    Func<IDbTransaction?> txAccessor)
    : CasSequenceCounterRepositoryBase(maxRetries: 32)
{
    protected override async Task<(bool Succeeded, long? Value)> TryIncrementOnceAsync(
        SequenceCounterKey key,
        long? maxValue,
        CancellationToken ct)
    {
        // 1. 依 (key.Scope, key.Name, key.Period) 讀取目前 value
        // 2. 若達 maxValue，回傳 (Succeeded: true, Value: null)
        // 3. 嘗試條件更新 WHERE value = @current；受影響筆數 == 1 回傳 (true, current + 1)，否則回傳 (false, null) 重試
        await Task.CompletedTask;
        throw new NotImplementedException();
    }
}
```

### 模式 B：原生單指令原子倉儲（例如 Redis Lua）

當儲存引擎能在一個原子命令內完成「檢查上限 + `INCR` + 寫入」（例如 Redis Lua Script 或 PostgreSQL `INSERT ... ON CONFLICT DO UPDATE ... RETURNING`），直接實作 `ISequenceCounterRepository` 並設定 `IsNativelyAtomic => true`：

```csharp
public sealed class RedisAtomicCounterRepository(IDatabase redis) : ISequenceCounterRepository
{
    public bool IsNativelyAtomic => true;

    public async Task<long?> TryNextAsync(
        SequenceCounterKey key,
        long? maxValue = null,
        CancellationToken ct = default)
    {
        // 透過單一 Lua script 執行：
        // 若 maxValue 存在且 current >= maxValue，回傳 nil；否則 INCRBY 1 並回傳新值
        await Task.CompletedTask;
        throw new NotImplementedException();
    }
}
```

:::info 多鍵欄位注意事項
切勿省略 `key.Scope` 或 `key.Period` 的 `null` 與空字串區分（建議比照 EF Core 橋接套件以 `"g"` / `"s:{scope}"` 或顯式欄位正規化）。
:::

## 實作 `ISerialDefinitionRepository`

定義倉儲直接以完整的 `SerialDefinition` 進行整棵讀寫，序列化建議直接使用 `SerialJson.Options`：

```csharp
public interface ISerialDefinitionRepository
{
    Task<SerialDefinition?> FindAsync(string name, string? scope = null, CancellationToken ct = default);
    Task<IReadOnlyList<SerialDefinition>> GetListAsync(string? scope = null, CancellationToken ct = default);
    Task SaveAsync(SerialDefinition definition, string? scope = null, CancellationToken ct = default);
    Task<bool> DeleteAsync(string name, string? scope = null, CancellationToken ct = default);
}
```

透過 DI 或純 C# 掛上：

```csharp
builder.Services.AddSeqodometer(o => o
    .UseCounterRepository<RedisAtomicCounterRepository>(ServiceLifetime.Singleton)
    .UseDefinitionRepository<MySqlDefinitionRepository>(ServiceLifetime.Scoped));
```
