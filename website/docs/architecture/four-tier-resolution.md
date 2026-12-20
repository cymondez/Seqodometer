---
title: 四階解析與整棵取代機制
sidebar_position: 3
---

Seqodometer 採取 **S → G → C → D 四階整棵取代（Whole-Tree Replacement）** 解析規則定義：只要較高優先層存在同名發號機，即**完整取代**下層定義，絕不跨層合併部分 `Segments` 或欄位。

## 四階解析流程

```mermaid
flowchart LR
    REQ["查詢發號機 name / CurrentScope"]
    S{"S 層：目前 Scope 倉儲覆寫<br/>(scope != null)"}
    G{"G 層：全域資料庫倉儲<br/>(scope == null)"}
    C{"C 層：外部組態 ISerialDefinitionSource<br/>(appsettings.json / JSON)"}
    D{"D 層：程式碼預設定義<br/>(DefineDispenser)"}
    OUT["編譯 / 命中 SerialTemplateCache"]

    REQ --> S
    S -- 找到 --> OUT
    S -- 無 --> G
    G -- 找到 --> OUT
    G -- 無 --> C
    C -- 找到 --> OUT
    C -- 無 --> D
    D -- 找到 --> OUT
```

## 來源狀態（`SerialDispenserOrigin`）

透過 `ISerialDispenserManager.ListAsync()` 與 `GetAsync(name)` 取得的每台發號機都會附帶精確的來源判斷，方便管理介面決定可執行動作（如「刪除」 vs 「還原預設」）：

| Origin 值 | 含義 | 當目前 `Scope` 與下層的狀態 |
| :--- | :--- | :--- |
| `Own` | 自訂建立 | 僅存在於當前目標寫入層（`S` 或 `G`），所有較低層都沒有同名設定 |
| `Inherited` | 系統預設／繼承 | 當前目標寫入層未建立覆蓋，目前正沿用下層設定 |
| `Overridden` | 已覆寫預設 | 當前目標寫入層已有設定，並且整棵覆蓋了下層（`G`、`C` 或 `D`）同名規則 |

## 刪除結果（`SerialDeleteOutcome`）

呼叫 `ISerialDispenserManager.DeleteAsync(name)` 時，會鎖定該定義鍵並精準回傳狀態轉換結果：

- `Deleted`：已移除當前層設定，且下層無同名後備定義（徹底下線）。
- `RevertedToInherited`：已移除當前層覆蓋設定，系統自動回復套用下層繼承規則。
- `Inherited`：當前層原本就沒有覆寫設定，未動到底層任何資料。
- `NotFound`：四個階層皆找不到該發號機名稱。

## 記憶體快取、TTL 掃描與容量防護

當透過 `.UseDefinitionCache(ttl)` 啟用快取時（純 C# 為 `CachingSerialDefinitionRepository`；DI 環境為跨 Scoped 共用的 `SharedDefinitionCacheStore`）：

1. **主動失效**：經由 `SaveAsync` 或 `DeleteAsync` 異動後，立即清除該 `(scope, name)` 項目與對應層清單快取。
2. **週期過期清掃**：超過 `ttl` 間隔時主動清除已過期項目，避免閒置過期資料常駐記憶體。
3. **上限防護（預設 `1024` 筆）**：即使外部傳入大量不存在的發號機名稱造成負快取（`null`）累積，達上限時會優先淘汰負快取項目，其次依最早過期順序淘汰，確保記憶體有嚴格上界。
4. **不可變樣板快取**：`SerialTemplateCache` 在核心邏輯等價時直接重用已編譯的 `SerialTemplate`，免除重複反射與雜湊重算。
