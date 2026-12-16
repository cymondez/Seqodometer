# Seqodometer 架構設計與實作計畫書

> **文件性質**：獨立開源專案架構規格與實作藍圖  
> **目標框架**：`.NET 10`（`net10.0` LTS）  
> **設計範式**：領域驅動幾何運算（Stateless Mixed-Radix Odometer）＋ 六角架構（Ports & Adapters）＋ 最小介面隔離（ISP）

---

## 1. 專案願景與核心定位（Vision & Core Positioning）

**Seqodometer**（取自 *Sequence* ＋ *Odometer*）是一個專為 `.NET 10` 打造的高並行、無狀態混合基數里程表發號機與流水號引擎，致力於提供**零儲存引擎鎖定、零 ORM 耦合、可跨實例水平擴展**的企業級單據編號基礎設施。

### 1.1 解決的核心工程難題

1. **消滅 `MAX(No) + 1` 的並行撞號與全表掃描**：  
   在多實例、高並發環境中，從業務資料表查詢最大編號再加一不僅會引發嚴重的競態條件（Race Condition），亦隨著業務表膨脹而產生持續惡化的索引掃描開銷。`Seqodometer` 將計數狀態收斂為獨立且極簡的原子計數序列。
2. **以無狀態混合基數數學取代記憶體狀態機**：  
   傳統里程表套件常於記憶體內以 `IEnumerator` 或可變游標保存每個計數盤的位置，導致多伺服器節點狀態無法共享、行程重啟即歸零。`Seqodometer` 證明一排任意基數的計數盤在數學上嚴格等價於一個單調遞增整數，將外部化狀態壓縮至單一 `Int64`（`long`），實現真正的無狀態運算與跨請求樣板快取。
3. **雙軌編號模式（Dual-Mode Numbering）**：
   - **動態組合式里程表發號機（Dynamic Composable Odometer Dispensers）**：支援使用者或各隔離範疇於執行期透過結構化片段清單（常值 `literal`、日期 `date`、動態欄位 `field`、計數盤 `disk`——含數字 `0–9`、大寫英文 `A–Z`、以及支援多字元的自訂符號集）自由編排編號規則；內建型錄查詢、欄位候選值分頁篩選、免寫入驗證與前三號預覽、以及跨層定義覆蓋與回退能力。
   - **宣告式靜態流水號（Declarative Static Sequence Codes）**：提供程式碼宣告的輕量級字串樣板（例如 `M-{yyyy}-{seq:4}`、`INV-{yyyy}{MM}-{seq:5}`），滿足格式固定、無須後台動態編排的常見業務需求。
4. **嚴格的基礎設施、容器與分散式鎖隔離（Zero Storage / DI / Lock Lock-In）**：  
   - **儲存引擎零綁定**：核心引擎不假設底層存在 Entity、Aggregate、主鍵（`Guid`）、關聯式資料表、ORM 變更追蹤或特定的工作單元（Unit of Work）框架。無論引用端選用 **Redis（Lua 腳本）**、**Dapper／原生 SQL**、**NoSQL 文件庫**、**記憶體測試**，或是選配的 **EF Core 橋接套件**，皆透過同一套純粹的行為導向倉儲介面（Behavioral Repository Ports）無縫接入。
   - **容器與組態零綁定**：`Seqodometer.Abstractions` 與 `Seqodometer` 核心皆為**零外部 NuGet 相依（純 .NET 10 BCL + `System.Text.Json`）**，不綁定 `Microsoft.Extensions.DependencyInjection`、`IConfiguration` 或 `IOptions<T>`，可直接以純 C# 工廠 `SeqodometerRuntime.Create(...)` 啟動；MSDI 與標準組態系統整合則獨立封裝於選配套件 `Seqodometer.Extensions.DependencyInjection`。
   - **跨實例併發鎖定可抽換**：需要跨節點互斥保護的臨界區統一透過窄介面 `IDistributedLock` 隔離，核心僅提供單機 `LocalDistributedLock` 預設實作，並支援於多節點環境啟用 `RequireDistributedLock` 強制檢核，允許宿主無痛抽換 Redis、PostgreSQL Advisory Lock 等既有分散式鎖實作。

---

## 2. 四層核心架構與運作原理（Four-Layer Architecture & Operating Principles）

`Seqodometer` 採用職責單向分層的四層核心架構，將「外部持久化、分散式鎖與環境差異」、「期間不變量與序列鍵分桶」、「混合基數數學引擎」與「多層定義解析及管理邊界」明確切分。

### 2.1 四層架構全景圖

```mermaid
flowchart TD
    subgraph L4["Layer 4: 四階整棵定義解析與雙軌門面編排層 (Orchestration & Facade)"]
        FAC["ISerialDispenserFactory & ISerialDispenser\n(高頻取號入口 / SerialTemplateCache 不可變快取)"]
        MGR["ISerialDispenserManager\n(型錄 / 候選值查詢 / 驗證預覽 / 存檔 / 刪除 / 來源列舉)"]
        RES["SerialDefinitionResolver\n(S 範疇層 -> G 全域層 -> C 外部定義來源層 -> D 程式碼層\n整棵定義取代 + 選配 Caching Decorator)"]
        SEQ_CODE["ISequenceCodeGenerator\n(靜態字串樣板流水號門面 M-{yyyy}-{seq:4})"]
    end

    subgraph L3["Layer 3: 無狀態混合基數里程表領域引擎層 (Stateless Domain Engine)"]
        ODO["SerialTemplate\n(混合基數除法分解 / DFS 回溯 ParseOffset / 渲染)"]
        DEF["SerialDefinition & SerialSegment\n(Literal / Date / Field / Disk + 位置無關 JSON Converter)"]
        VAL["SerialDefinitionValidator\n(純函式結構與邏輯驗證 -> SerialValidationError 清單)"]
        STPL["SequenceTemplate\n(靜態樣板編譯與補零格式化)"]
    end

    subgraph L2["Layer 2: 期間不變量與動態計數鍵合成層 (Period Invariants & Key Synthesis)"]
        CLK_SYN["單次時間快照協調\n(同一 DateTimeOffset 同步推導 Period 與渲染日期)"]
        PER_INV["日期階層驗證與期間推導\n(None / Year / Month / Day -> 固定四位數年期間鍵)"]
        KEY_SYN["StructureHash & Key Synthesis\n(SHA-256 結構雜湊 + InKey 欄位雜湊 -> sn:name:h8:k32)"]
    end

    subgraph L1["Layer 1: 窄行為倉儲、分散式鎖與環境抽象層 (Narrow Behavioral Ports)"]
        REPO_CNT["ISequenceCounterRepository\n(TryNextAsync / IsNativelyAtomic)"]
        REPO_DEF["ISerialDefinitionRepository\n(Find / GetList / Save / Delete SerialDefinition)"]
        DEF_SRC["ISerialDefinitionSource\n(C 層外部／組態定義來源埠)"]
        DLOCK["IDistributedLock\n(TryAcquireAsync -> IDistributedLockHandle?)"]
        ENV_PORTS["極薄環境與欄位擴充埠\n(IContextValueSource / ISerialScopeAccessor / ISerialClock)"]
    end

    subgraph Adapters["外部儲存、分散式鎖與宿主適配器 (Pluggable Adapters)"]
        AD_MEM["內建 Pure-BCL 預設實作\n(InMemory 倉儲 / LocalDistributedLock / DictionarySource)"]
        AD_DI["選配 Seqodometer.Extensions.DependencyInjection\n(MSDI 容器註冊 / IConfiguration 來源 / IOptions 驗證)"]
        AD_EF["選配 Seqodometer.EntityFrameworkCore\n(標準 DbContext 橋接套件)"]
        AD_CUSTOM["引用端自有實作\n(Redis Lua / Redis Lock / Dapper SQL / 自訂組態)"]
    end

    FAC --> RES
    FAC --> ODO
    FAC --> CLK_SYN
    FAC --> KEY_SYN
    FAC --> REPO_CNT
    FAC --> DLOCK
    MGR --> RES
    MGR --> VAL
    MGR --> ODO
    MGR --> ENV_PORTS
    MGR --> DLOCK
    SEQ_CODE --> STPL
    SEQ_CODE --> CLK_SYN
    SEQ_CODE --> REPO_CNT
    SEQ_CODE --> DLOCK
    RES --> REPO_DEF
    RES --> DEF_SRC
    RES --> ENV_PORTS
    ODO --> DEF
    ODO --> PER_INV
    VAL --> DEF
    VAL --> ODO
    CLK_SYN --> ENV_PORTS
    CLK_SYN --> PER_INV
    KEY_SYN --> ENV_PORTS

    AD_MEM -. "實作" .-> REPO_CNT
    AD_MEM -. "實作" .-> REPO_DEF
    AD_MEM -. "實作" .-> DLOCK
    AD_MEM -. "實作" .-> DEF_SRC
    AD_DI -. "橋接" .-> DEF_SRC
    AD_EF -. "實作" .-> REPO_CNT
    AD_EF -. "實作" .-> REPO_DEF
    AD_CUSTOM -. "實作" .-> REPO_CNT
    AD_CUSTOM -. "實作" .-> REPO_DEF
    AD_CUSTOM -. "實作" .-> DLOCK
```

### 2.2 執行期四階段取號流水線

```mermaid
flowchart LR
    S1["1. 四階整棵定義解析\nS -> G -> C -> D\n取得不可變 SerialTemplate"] --> S2["2. 單次時間快照與鍵合成\nISerialClock + IContextValueSource\n算出 CounterKey 與 Period"]
    S2 --> S3["3. 帶上限守門的原子計數\nISequenceCounterRepository\nTryNextAsync(key, maxValue)"]
    S3 --> S4["4. 混合基數里程表渲染\n由右至左取餘與整除分解\n輸出最終編號字串"]
```

### 2.3 四層運作原理與架構優點深度解析

#### Layer 1：窄行為倉儲、分散式鎖與環境抽象層（Narrow Behavioral Ports Layer）
- **運作原理**：  
  以「需要做什麼行為（Tell, Don't Ask）」而非「如何存取資料表（CRUD）」來定義邊界：
  - `ISequenceCounterRepository` 僅暴露單一方法 `TryNextAsync(SequenceCounterKey key, long? maxValue, CancellationToken ct)` 及預設屬性 `bool IsNativelyAtomic => false`，由實作端原子地檢查上限並遞增計數，並讓單指令原生的倉儲（例如 Redis Lua）主動宣告免除額外分散式鎖往返。
  - `ISerialDefinitionRepository` 直接以領域物件 `SerialDefinition` 與選配範疇 `string? scope` 為讀寫單位（`FindAsync`、`GetListAsync`、`SaveAsync`、`DeleteAsync`）。
  - `ISerialDefinitionSource` 將四階解析中的 `C` 層外部／組態定義讀取抽象為純介面（純 C# 可使用 `DictionarySerialDefinitionSource` 或 `JsonSerialDefinitionSource`；DI 橋接套件則提供 `ConfigurationSerialDefinitionSource`）。
  - `IDistributedLock` 以 `TryAcquireAsync(string name, TimeSpan timeout, CancellationToken ct)` 回傳 `IDistributedLockHandle?`（繼承 `IAsyncDisposable`），統一隔離多實例併發寫入與非原生原子計數遞增的臨界區；核心預設搭載單機 `LocalDistributedLock`。
  - 環境介面收斂為 `IContextValueSource`（動態欄位取值）、`ISerialScopeAccessor`（當前範疇識別）與 `ISerialClock`（含時區語意的現在時間）。
- **架構優點**：  
  - **極致的儲存與鎖定自由度**：Redis 實作 `ISequenceCounterRepository` 只需一段檢查 `maxValue` 的 `INCR` Lua 腳本並回報 `IsNativelyAtomic => true`；PostgreSQL / Dapper 只需一句 `INSERT ... ON CONFLICT DO UPDATE ... RETURNING`；分散式鎖也能直接對接宿主現有的 Redis、SQL Advisory Lock 或 ZooKeeper 實作，無須為不存表的技術強行實作 `Insert`/`Update`/`FindById`。
  - **零框架滲透**：所有介面簽章完全不包含 ORM 型別、主鍵型別、`IServiceProvider`、`IConfiguration` 或交易控制介面，應用領域專案只須引用最輕量的 `Seqodometer.Abstractions`。

#### Layer 2：期間不變量與動態計數鍵合成層（Period Invariants & Key Synthesis Layer）
- **運作原理**：
  - **日期階層不變量與期間推導**：重設期間（`None`、`Year`、`Month`、`Day`）可省略由日期片段最細單位自動推導，或顯式指定為**更粗的期間**（例如顯示 `yyyyMMdd` 但 `Period = Year`），但**嚴禁期間比顯示日期更細**。凡啟用週期性重設，日期格式必須構成嚴格階層（`Day` 必須同時顯示年、月、日；`Month` 必須顯示年、月；`Year` 必須顯示年；`ddd`/`dddd` 星期幾與引號字面不計入日期識別），期間鍵年份固定四位數（`2027`、`2027-10`、`2027-10-12`）。
  - **單次時間快照原則**：每次取號僅讀取一次 `ISerialClock.GetNowAsync()`，並將同一個 `DateTimeOffset` 同時傳入期間計算（`PeriodOf`）與編號格式化（`Render`），根絕跨午夜或跨年那一毫秒產生的期間／日期不一致重號。
  - **欄位雙面值與 `StructureHash` 分流**：值來源回傳 `SerialValue(Key, Text)`；當欄位標記 `InKey = true` 時，以穩定識別 `Key`（如設備 ID）參與序列分桶，以顯示文字 `Text`（如設備簡碼）印製於單號。序列名稱由公式自動合成：
    $$\text{CounterName} = \texttt{"sn:"} + \text{Name} + \texttt{":"} + \text{StructureHash}_{8} + [\texttt{":"} + \text{InKeyValuesHash}_{32}]$$
    其中 `StructureHash` 涵蓋 `Disks | Sorted KeyFields | Period | StartOffset` 的 SHA-256 前 8 碼；`InKeyValuesHash` 為所有入鍵欄位依名稱排序後的 `Key` 值 SHA-256 前 32 碼，總長恆定 $\le 128$ 字元。
- **架構優點**：
  - **從設計期杜絕重號**：不可能出現「樣板只顯示 `MMdd` 卻每天從 1 重數，隔年同一天發出重複編號」的隱性錯誤。
  - **無痛規則演進**：當業務端僅微調常值分隔符、日期顯示格式（如 `yyyyMMdd` 改 `yyyy/MM/dd`）或不入鍵的顯示欄位時，`StructureHash` 保持不變、流水號無縫延續；當調整計數盤位數、起始值、重設期間或入鍵欄位時，`StructureHash` 自動變化並切分出全新計數序列，新舊規則互不干擾。

#### Layer 3：無狀態混合基數里程表領域引擎層（Stateless Mixed-Radix Odometer Domain Engine）
- **運作原理**：
  - **混合基數計算**：若發號機依序包含 $m$ 個計數盤，第 $i$ 個盤的符號表長度（基數）為 $R_i$（數字盤 $10$、大寫英文盤 $26$、自訂盤依符號陣列長度決定），則該序列在單一期間與入鍵分桶下的最大容量為：
    $$\text{Capacity} = \prod_{i=0}^{m-1} R_i$$
  - **DFS 回溯起始值匹配（`ParseOffset`）**：當定義指定起始值 `Start`（例如 `"AB1"`）且自訂盤含多字元前綴重疊符號（例如 `["A", "AB"]` 接續數字盤）時，`ParseOffset` 以深度優先搜尋逐盤比對符號並在後續盤無法匹配時自動回溯，找出唯一對應的起始整數偏移量 `StartOffset`（未指定為 $0$）。
  - **由右至左進位分解（`Decompose`）**：取得倉儲原子發出的當期第 $\text{ordinal}$ 號（$1$-based）後，計算目標位置 $\text{offset} = \text{StartOffset} + \text{ordinal} - 1$，依各盤基數由最右盤（最低位）往左進行餘數與整除運算：
    $$\text{pos}_i = \text{offset} \bmod R_i, \qquad \text{offset}_{\text{next}} = \lfloor \text{offset} / R_i \rfloor$$
    最後依定義的 `Segments` 順序輸出字串。因常值、日期與欄位不屬於盤空間，進位會自然跨越中間所有非盤片段（例如 `{A}{D}{D}-DOC-{A}{D}{D}` 在 `A00-DOC-Z99` 的下一號精準渲染為 `A01-DOC-A00`）。
  - **位置無關 JSON 契約與結構化驗證**：自訂 `SerialSegmentJsonConverter` 不要求前端將 `"type"` 鑑別屬性置於 JSON 物件首位，並由 `JsonCamelCaseEnumConverter<TEnum>` 保證任意 `JsonSerializerOptions` 下列舉皆為 camelCase 字串。`SerialDefinitionValidator` 以純函式一次回傳所有驗證錯誤碼清單。
- **架構優點**：
  - **完全無狀態與不可變**：編譯後的 `SerialTemplate` 為純不可變物件（Immutable），無執行緒安全風險，可長駐行程記憶體快取；多實例不需同步盤游標、重啟不丟失狀態。
  - **超越單純十進位的編碼空間**：在有限單號長度內（例如 4 碼英數混合盤）透過混合基數大幅擴展單日／單設備可發容量，並支援中文、天干或業務自訂符號進位。

#### Layer 4：四階整棵定義解析與雙軌門面編排層（Four-Tier Resolution & Facade Orchestration Layer）
- **運作原理**：
  - **四階整棵取代（`S → G → C → D`）**：`SerialDefinitionResolver` 依優先順序查詢 **範疇層 `S`**（`ISerialDefinitionRepository` 傳入 `CurrentScope`）→ **全域層 `G`**（`ISerialDefinitionRepository` 傳入 `scope: null`）→ **外部／組態來源層 `C`**（`ISerialDefinitionSource`，純 C# 可接 `Dictionary` / `Json` 來源，DI 環境自動橋接 `IConfiguration` 的 `Seqodometer:Dispensers` 區段）→ **程式碼層 `D`**（啟動註冊的預設 `SerialDefinition`）。一旦在較高層找到同名定義，**整棵定義完整取代下層**，絕不跨層合併部分片段。
  - **選配快取裝飾器（Caching Decorator）**：`CachingSerialDefinitionRepository` 可包覆任意 `ISerialDefinitionRepository` 實作，於 `FindAsync` 與 `GetListAsync` 層級提供可組態 TTL 的記憶體快取，並在 `SaveAsync`／`DeleteAsync` 時精準失效，降低高頻取號時的定義查詢負載。
  - **帶上限守門與分散式鎖協同**：取得 `ordinal` 前，核心先計算剩餘最大可用次數 `maxValue = Capacity - StartOffset`（靜態樣板設定 `SequenceOverflow.Throw` 時則為 $10^{\text{MinimumDigits}} - 1$，且於 `MinimumDigits == 19` 時安全比對上限）。對非原生原子倉儲（`!repo.IsNativelyAtomic`），門面先透過 `IDistributedLock` 鎖定該計數鍵桶再呼叫 `TryNextAsync`；管理端的 `SaveAsync`／`DeleteAsync` 則以定義鎖保護寫入與快取失效。一旦達到容量上限，倉儲直接回傳 `null`，核心拋出 `SerialExhaustedException`（或 `SequenceOverflowException`），**既不會消耗下一號，也不強制依賴外部資料庫回滾**。
- **架構優點**：
  - **杜絕跨層片段混雜的致命 Bug**：若全域層定義 10 個片段，某租戶／廠區覆蓋為 6 個片段，傳統設定系統逐鍵合併會意外殘留全域層的第 7～10 個片段；整棵取代語意讓發號機規則永遠自洽一致。
  - **一致的管理與預覽體驗**：`ISerialDispenserManager` 自動整合 `Own` / `Inherited` / `Overridden` 來源標記與 `RevertedToInherited` 刪除回復語意，並以同一套領域引擎生成預覽樣本，確保「所見即所發」。

### 2.4 發號瞬間原子性與跨實例分散式鎖機制（Issuance Atomicity & IDistributedLock）

當多個應用實例（Pods / VMs / Workers）同時發出取號請求時，系統必須同時保證**發號瞬間線性一致（不重號、不漏號）**且**不強制綁死特定鎖定或資料庫技術**。`Seqodometer` 透過數學三階段拆分與 `IDistributedLock` 隔離達至此目標。

#### 1. 三階段雙射分解：為何序列化計數遞增即等價於全鏈路原子發號？

單次發號流程在執行期間嚴格切割為三個階段：
1. **步驟 1（純本地確定性鍵計算）**：取得單次 `ISerialClock` 時間快照後，無狀態推導 `Period` 與 `SequenceCounterKey`（含 `Scope`、`CounterName`、`StructureHash`、`InKey` 雜湊）以及剩餘上限 `maxValue`。
2. **步驟 2（唯一共享可變臨界點）**：對指定 `SequenceCounterKey` 呼叫 `ISequenceCounterRepository.TryNextAsync(key, maxValue)`，原子讀取並遞增單調序號 `ordinal`（$1 \le \text{ordinal} \le \text{maxValue}$）。
3. **步驟 3（純本地雙射運算與渲染）**：取得唯一的 `ordinal` 後，本地計算 $\text{offset} = \text{StartOffset} + \text{ordinal} - 1$，再以 `SerialTemplate` 進行混合基數除法分解與字串渲染。

由於步驟 1 與步驟 3 完全無共享狀態、無 IO 且具決定性，且在同一個 `StructureHash` 定義版本下，從正整數 `ordinal` 到最終輸出編號字串之間是嚴格的**一對一映射（Bijection）**。因此，只要確保步驟 2 在跨實例間呈現線性化序列化執行，整個發號行為便在語意上具備嚴格的跨節點原子性。

#### 2. 跨實例併發取號時序（`IDistributedLock` 序列化計數臨界區）

```mermaid
sequenceDiagram
    autonumber
    participant NodeA as "實例 A (Seqodometer)"
    participant NodeB as "實例 B (Seqodometer)"
    participant Lock as "IDistributedLock (宿主實作如 Redis)"
    participant CntRepo as "ISequenceCounterRepository (IsNativelyAtomic = false)"

    par 兩個不同節點同時請求同一發號機與鍵值組
        NodeA->>Lock: TryAcquireAsync("seq:cnt:tenant-a:order:2026-10", AcquireTimeout)
    and
        NodeB->>Lock: TryAcquireAsync("seq:cnt:tenant-a:order:2026-10", AcquireTimeout)
    end

    Lock-->>NodeA: 回傳 Handle A (互斥鎖取得成功)
    Note right of NodeB: 實例 B 在此退避重試等待，直至超時或取得鎖

    NodeA->>CntRepo: TryNextAsync(key, maxValue)
    CntRepo-->>NodeA: ordinal = 1
    NodeA->>Lock: Handle A DisposeAsync() [釋放鎖]
    Note over NodeA: 本地純 CPU 渲染 (offset = StartOffset + 0) -> "202610-0001"

    Lock-->>NodeB: 回傳 Handle B (接續取得鎖)
    NodeB->>CntRepo: TryNextAsync(key, maxValue)
    CntRepo-->>NodeB: ordinal = 2
    NodeB->>Lock: Handle B DisposeAsync() [釋放鎖]
    Note over NodeB: 本地純 CPU 渲染 (offset = StartOffset + 1) -> "202610-0002"
```

#### 3. 兩組臨界區鎖鍵設計與原生原子旁路（`IsNativelyAtomic`）

`Seqodometer` 將需要跨節點互斥的臨界區精準收斂至兩類細粒度資源鎖鍵（皆可透過 `SeqodometerLockingOptions.KeyPrefix` 加上應用程式隔離前綴，預設為 `"seq:"`）：

| 臨界區類別 | 鎖鍵格式（預設前綴 `seq:`） | 保護範圍與併發語意 |
| :--- | :--- | :--- |
| **計數遞增鎖** | `{KeyPrefix}cnt:{Scope ?? "_"}:{CounterName}:{Period ?? "_"}` | 僅在目標計數器實作回報 `IsNativelyAtomic == false` 時啟用，保護「檢查 `maxValue` ＋ 懶建列 ＋ 遞增計數」的臨界區；若於 `AcquireTimeout` 內無法取得鎖，拋出 `TimeoutException`。 |
| **定義寫入鎖** | `{KeyPrefix}def:{Scope ?? "_"}:{DefinitionName}` | 保護 `ISerialDispenserManager.SaveAsync` 與 `DeleteAsync` 的跨節點讀-改-寫與定義快取失效時序，防止多後台管理員或自動部署腳本同時覆寫同一定義造成更新遺失。 |

- **原生原子倉儲免鎖旁路**：當計數器實作於單一儲存命令內即已完成無鎖原子性（例如 Redis 單支 Lua 腳本、或 PostgreSQL 單條 `INSERT ... ON CONFLICT DO UPDATE ... RETURNING`），只需覆寫 `IsNativelyAtomic => true`，門面便會直接呼叫 `TryNextAsync` 而不觸發 `IDistributedLock`，消除多餘的網路 RTT 並最大化高併發吞吐量。

#### 4. `LocalDistributedLock` 預設與叢集誤用防護（`RequireDistributedLock`）

- **純 BCL 單機預設**：`Seqodometer` 核心內建 `LocalDistributedLock`（以執行緒安全的 `ConcurrentDictionary<string, SemaphoreSlim>` 維護各資源鎖鍵的跨執行緒互斥），讓單機服務與整合測試開箱即具備完整的執行緒安全保障，零外部相依。
- **叢集誤用快速失敗（Fail-Fast）**：於多實例水平擴展環境，若誤留單機 `LocalDistributedLock`，不同節點之間將無法互斥。架構因此提供 `SeqodometerLockingOptions.RequireDistributedLock`（預設 `false`）：一旦設為 `true`，無論是 `SeqodometerRuntime.Create(...)` 建構階段或 `Seqodometer.Extensions.DependencyInjection` 的 Post-Configuration 啟動檢核，只要偵測到當前解析到的 `IDistributedLock` 仍為 `LocalDistributedLock`，即於啟動期立即拋出 `InvalidOperationException` 中斷啟動。

#### 5. 外層未提交資料庫交易的雙重防護（Outer Uncommitted Transaction Protection）

若呼叫端在外層自行開啟了一個尚未提交（Uncommitted）的資料庫交易 `Tx`，並在 `Tx` 內呼叫 `NextAsync` 取號，需特別注意一個微秒級時間窗問題：`IDistributedLock` 在 `TryNextAsync` 回傳並離開取號函式時即已釋放鎖控制權（遠早於外層 `Tx.Commit()`），此時實例 B 若取得分散式鎖並立即讀取同一筆資料庫計數列，在 `READ COMMITTED` 隔離級別下可能讀到實例 A 提交前的舊值。

針對此情境，支援外層交易語意的關聯式倉儲實作（包含選配的 `Seqodometer.EntityFrameworkCore`）採用**分散式鎖 ＋ 資料庫交易內並發控制**的雙重防護：
1. **外層 `IDistributedLock`**：將同一序列鍵的多實例請求預先排隊序列化，消弭無序的死結與初始列（Initial Row）首次建列碰撞。
2. **內層資料庫列級鎖或樂觀並發權杖（`ConcurrencyToken`）**：在 `Tx` 尚未提交前，資料庫引擎透過 `UPDATE` 持有的列級獨佔鎖或 `Value` 欄位 `ConcurrencyToken` 攔截重疊讀取，使實例 B 自然等待或觸發樂觀重試，直至實例 A 的 `Tx` 提交（確認 `ordinal` 遞增）或回滾（自動將號碼收回供實例 B 繼承重發）。

---

## 3. OOP 職責邊界原則與非目標（Architectural Boundaries & Non-Goals）

為了維持 `Seqodometer` 作為純粹開源基礎函式庫的長期可維護性與低整合門檻，本架構刻意劃定以下邊界（**明確不做的事**）：

| 設計面向 | 傳統重量級框架的常見綁定（本專案拒絕採用） | `Seqodometer` 的獨立開源設計決策 | 架構收益 |
| :--- | :--- | :--- | :--- |
| **倉儲契約形態** | 定義泛型 `IEntity<TKey>`、`AggregateRoot` 與泛型 CRUD `IRepository<TEntity, TKey>`，強迫儲存層具有資料表主鍵與變更追蹤。 | **只定義專責窄行為介面**：`ISequenceCounterRepository`（單一 `TryNextAsync` ＋ `IsNativelyAtomic` 標記）與 `ISerialDefinitionRepository`（直接存取 `SerialDefinition`）。 | 完全消除 ORM 假設；Redis `INCR`、SQL Sequence、NoSQL 與檔案儲存無須偽造 Entity 即可直接實作。 |
| **容器與組態解耦** | 將 `Microsoft.Extensions.DependencyInjection`、`IConfiguration`、`IOptions<T>` 與 Service Locator 焊死於核心程式庫，強迫非 Web／無容器環境載入宿主框架。 | **`Seqodometer` 核心零外部相依**：純 C# 工廠 `SeqodometerRuntime.Create(...)`、純 POCO 選項、`ISerialDefinitionSource` 外部定義來源埠與 `Func<IContextValueSource>` 委派工廠；MSDI 整合獨立為 `Seqodometer.Extensions.DependencyInjection`。 | Console、Worker、桌面程式或第三方 DI 框架（Autofac、Lamar）皆可零負擔直連核心。 |
| **跨實例併發鎖定** | 核心強制綁死某家 Redis Client SDK，或放任跨實例於非原子倉儲上產生雙花與跳號競態。 | 透過 **`IDistributedLock`**（`TryAcquireAsync` → `IDistributedLockHandle?`）隔離跨實例臨界區；核心預設單機 `LocalDistributedLock`，搭配 `RequireDistributedLock` 啟動檢核、`IsNativelyAtomic` 免鎖旁路與外層 DB 交易並發防護。 | 單機與測試零外部元件即可安全執行；叢集環境一鍵接入宿主既有 Redis／SQL 鎖，且防範誤用單機鎖。 |
| **交易生命週期** | 內建工作單元（Unit of Work）抽象、隱式執行上下文或強制依賴動態代理攔截器來開啟與提交交易。 | **不介入交易管理**。交易邊界完全由宿主應用與其 `ISequenceCounterRepository` 實作決定；容量上限透過 `maxValue` 前置原子守門避免空耗。 | 零動態代理相依、零非預期的隱式交易嵌套；若呼叫端已開啟資料庫交易，相容交易的倉儲寫入（如 EF Core `ConcurrencyToken` ＋列鎖）自動跟隨提交或回滾。 |
| **多租戶與時區系統** | 強綁定特定的 `Guid?` 租戶解析框架、組態鍵攤平規則及設定管理子系統。 | 收斂為單屬性 **`ISerialScopeAccessor`**（`string? CurrentScope`，同時支援租戶 ID、廠區碼或單體應用）與單方法 **`ISerialClock`**。 | `string?` 範疇相容任何企業識別模型（GUID、整數、字串代碼）；單租戶應用無須引入多租戶套件即可運作。 |
| **多語系與查詢模型** | 強綁定特定虛擬檔案系統資源抽象，或在領域模型與執行上下文塞入動態解析容器。 | `DisplayName` 回歸純 `string?`；驗證回傳結構化 `SerialValidationError(Code, Arguments)`；選配輕量 `ISerialMessageFormatter` 內建 `en` / `zh-Hant`；值來源改用明確注入與專用 `SerialValueQuery`。 | 徹底消除 Service Locator 反模式；前端與應用層可直接使用錯誤代碼自行翻譯，或沿用內建多語系格式化器。 |

---

## 4. 解耦合 NuGet 套件規劃與依賴拓撲（NuGet Package Architecture）

本專案僅鎖定 **`net10.0`**，充分利用 `.NET 10` 原生 `System.TimeProvider`、`System.Threading.Lock`、`Guid.CreateVersion7()` 與現代 C# 語言特性，不保留過時執行時期的條件編譯負擔。依據**無環相依原則（ADP）**與**穩定抽象原則（SAP）**，將系統拆分為「兩個零相依核心套件 ＋ 兩個嚴格選配基礎設施套件」。

### 4.1 套件相依拓撲圖（嚴格無環單向依賴 ADP）

```mermaid
flowchart BT
    subgraph OfficialPackages["Seqodometer 開源發行套件 (4 NuGet Packages)"]
        ABS["Seqodometer.Abstractions (net10.0)\n- 公開門面與倉儲／鎖定／定義來源窄介面 (Ports)\n- 領域模型與 JSON 多型轉換器\n- 例外型別與結構化驗證錯誤\n[0 外部 NuGet 相依，僅 BCL + System.Text.Json]"]

        CORE["Seqodometer (net10.0)\n- SerialTemplate 混合基數引擎與 SequenceTemplate\n- SeqodometerRuntime.Create 純 C# 啟動入口與純 POCO 選項\n- CachingSerialDefinitionRepository & CasSequenceCounterRepositoryBase\n- In-Memory 倉儲 / LocalDistributedLock / Dictionary & Json Source\n[0 外部 NuGet 相依，純 .NET 10 BCL + System.Text.Json]"]

        DI["Seqodometer.Extensions.DependencyInjection (net10.0)\n- AddSeqodometer Fluent Builder & IServiceCollection 擴充\n- ConfigurationSerialDefinitionSource (IConfiguration C 層橋接)\n- IOptions 驗證 & RequireDistributedLock 啟動防呆檢核\n[相依 Microsoft.Extensions.* Abstractions & Options]"]

        EFCORE["Seqodometer.EntityFrameworkCore (net10.0)\n- 選配標準 DbContext 橋接實作 (支援 DI 與純 C# 直接實例化)\n- internal 持久化資料列與 ModelBuilder 映射\n- Savepoint 懶建列 + ConcurrencyToken / 行鎖併發重試\n[相依 Microsoft.EntityFrameworkCore.Relational]"]
    end

    subgraph ExternalEcosystem["外部應用與客製化基礎設施實作"]
        APP_DOMAIN["應用領域層專案\n(實作 IContextValueSource / 引用 SerialDefinition)"]
        APP_PURE["純 C# / CLI / 無容器主機\n(直接呼叫 SeqodometerRuntime.Create)"]
        APP_REDIS["引用端 Redis / Dapper 客製化實作\n(實作 ISequenceCounterRepository & IDistributedLock)"]
        APP_HOST["ASP.NET Core / Generic Host 應用\n(選用 DI + 可選配 EF Core 橋接)"]
    end

    CORE --> ABS
    DI --> CORE
    DI --> ABS
    EFCORE --> CORE
    EFCORE --> ABS
    APP_DOMAIN --> ABS
    APP_PURE --> CORE
    APP_REDIS --> ABS
    APP_REDIS --> CORE
    APP_HOST --> DI
    APP_HOST --> EFCORE
    APP_HOST --> APP_DOMAIN
```

### 4.2 套件規格一覽

| NuGet 套件 ID | 目標受眾 | 外部 NuGet 相依 | 核心內容與職責 |
| :--- | :--- | :--- | :--- |
| **`Seqodometer.Abstractions`** | 應用領域層、Web API DTO 契約專案、第三方儲存／鎖定實作者 | **無**（僅 .NET 10 BCL） | 定義 `ISequenceCounterRepository`、`ISerialDefinitionRepository`、`ISerialDefinitionSource`、`IDistributedLock`、`IDistributedLockHandle`、`ISerialScopeAccessor`、`ISerialClock`、`IContextValueSource`、`ISerialDispenserFactory`、`ISerialDispenserManager`、`ISequenceCodeGenerator`、領域模型及 JSON 轉換器。 |
| **`Seqodometer`** | 純 C# 程式、微服務、CLI 工具、單元測試、第三方容器架構 | **無**（僅 .NET 10 BCL 與內建 `System.Text.Json`） | 封裝里程表除法引擎、回溯 `ParseOffset`、樣板編譯、純函式驗證器、四階定義解析器、快取裝飾器、`CasSequenceCounterRepositoryBase`、純 POCO 選項（含 `SeqodometerLockingOptions`）、`LocalDistributedLock`、`Dictionary`／`Json` 定義來源、`InMemory` 倉儲、雙語訊息格式化器及無容器入口 `SeqodometerRuntime.Create(...)`。 |
| **`Seqodometer.Extensions.DependencyInjection`** *(選配宿主套件)* | 使用 ASP.NET Core、`Microsoft.Extensions.Hosting` 或 MSDI 的應用 | `Microsoft.Extensions.Configuration.Abstractions`<br/>`Microsoft.Extensions.DependencyInjection.Abstractions`<br/>`Microsoft.Extensions.Options`<br/>`Microsoft.Extensions.Options.ConfigurationExtensions` | 提供 `services.AddSeqodometer(...)` Fluent Builder、`ConfigurationSerialDefinitionSource`（綁定 `IConfiguration` 的 `Seqodometer:Dispensers`）、基於 `IServiceProvider` 的 `AddContextValue<TSource>()`、以及結合 `IOptions<T>` 的啟動期驗證（含 `RequireDistributedLock` 叢集防呆檢核）。 |
| **`Seqodometer.EntityFrameworkCore`** *(選配儲存橋接套件)* | 選用 EF Core 作為資料庫存取層的專案 | `Microsoft.EntityFrameworkCore.Relational` (`10.0.*`) | 對任何標準 `DbContext` 提供即插即用的計數器與定義儲存實作（同時支援手動建構或 `IServiceCollection` 擴充註冊）。內部使用 `internal SequenceCounterRow`（預設表名 `seqodometer_counters`）與 `internal SerialDefinitionRow`（預設表名 `seqodometer_definitions`），**不外洩任何 Entity 型別**。 |

### 4.3 選配 `Seqodometer.EntityFrameworkCore` 橋接關鍵設計

1. **完全獨立於特製基底類別**：透過泛型 `TDbContext : DbContext` 直接注入標準 EF Core `DbContext`，引用端只需在 `OnModelCreating` 呼叫一行 `modelBuilder.ConfigureSeqodometer(...)`（可獨立選擇只掛載計數表、只掛載定義表、或同時掛載並自訂表名與 Schema）。
2. **PostgreSQL / SQL Server `NULL` 唯一索引防護**：計數表與定義表的 `(Scope, Name, Period)` 唯一索引在一般關聯式資料庫中無法約束 `Scope IS NULL`（全域層／單租戶列），橋接套件會自動偵測 Provider 名稱，針對 `Npgsql` 與 `SqlServer` 補建 `WHERE scope IS NULL`（或 `[scope] IS NULL`）的 Partial Unique Index。
3. **Savepoint 相容、樂觀並行重試與分散式鎖雙重防護**：建列撞唯一索引時倚靠 EF Core 在既有交易內的 Savepoint 復原並將 `Entry.State = EntityState.Detached`，避免污染 PostgreSQL 外層交易或引發 SQLite 巢狀寫入鎖死鎖；`Value` 欄設為 `IsConcurrencyToken()`，並覆用核心提供的 `CasSequenceCounterRepositoryBase` 重試機制。搭配門面層 `IDistributedLock`，形成「跨實例先行排隊減少碰撞 ＋ 資料庫交易內並發控制防止未提交交易重號」的雙重保障。
4. **獨立 DbContext 路由選配（`ISeqodometerDbContextAccessor<TDbContext>`）**：支援單庫直接解析 Scoped `TDbContext`；若多租戶架構採「租戶業務庫分離、全域定義庫集中」部署，僅需覆寫 Accessor 依 `SeqodometerDbKind.Counter`（當下範疇庫）與 `SeqodometerDbKind.Definition`（Host 主庫）回傳對應 `DbContext` 即可。

### 4.4 非 EF Core 實作示範與相容分散式鎖選型指南

以下示範證明引用端完全無須安裝 EF Core 即可對接任意儲存引擎，並展示如何依既有基礎設施挑選並轉接相容的分散式鎖套件：

#### 範例 A：Redis 實作 `ISequenceCounterRepository`（原子腳本守住上限）

```csharp
public sealed class RedisSequenceCounterRepository(IConnectionMultiplexer redis)
    : ISequenceCounterRepository
{
    public bool IsNativelyAtomic => true;

    private const string Script = """
        local current = tonumber(redis.call('GET', KEYS[1]) or '0')
        local maxVal = tonumber(ARGV[1])
        if maxVal > 0 and current >= maxVal then
            return nil
        end
        return redis.call('INCR', KEYS[1])
        """;

    public async Task<long?> TryNextAsync(
        SequenceCounterKey key, long? maxValue = null, CancellationToken ct = default)
    {
        var db = redis.GetDatabase();
        var redisKey = $"seq:{key.Scope ?? "_"}:{key.Name}:{key.Period ?? "_"}";
        var result = await db.ScriptEvaluateAsync(
            Script,
            keys: [(RedisKey)redisKey],
            values: [maxValue ?? 0]);

        return result.IsNull ? null : (long)result;
    }
}
```

#### 範例 B：Dapper / PostgreSQL 實作 `ISequenceCounterRepository`（單句原子 Upsert＋上限檢查）

```csharp
public sealed class DapperSequenceCounterRepository(NpgsqlConnection connection)
    : ISequenceCounterRepository
{
    private const string Sql = """
        INSERT INTO seqodometer_counters (scope, name, period, value)
        VALUES (@Scope, @Name, @Period, 1)
        ON CONFLICT (COALESCE(scope, ''), name, COALESCE(period, ''))
        DO UPDATE SET value = seqodometer_counters.value + 1
        WHERE @MaxValue IS NULL OR seqodometer_counters.value < @MaxValue
        RETURNING value;
        """;

    public Task<long?> TryNextAsync(
        SequenceCounterKey key, long? maxValue = null, CancellationToken ct = default)
        => connection.ExecuteScalarAsync<long?>(
            new CommandDefinition(Sql, new { key.Scope, key.Name, key.Period, MaxValue = maxValue }, cancellationToken: ct));
}
```

> 註：上例的 PostgreSQL `INSERT ... ON CONFLICT DO UPDATE ... RETURNING` 單條 SQL 指令本身已具備原子檢驗與遞增能力，可選擇覆寫 `public bool IsNativelyAtomic => true;`，讓發號門面自動略過 `IDistributedLock` 鎖定成本。

#### 相容 .NET 分散式鎖套件建議清單

`Seqodometer` 核心僅內建單機 `LocalDistributedLock` 以保持零外部相依；多節點環境建議搭配 `RequireDistributedLock = true`，並依團隊現有基礎設施從下列社群成熟套件或宿主鎖服務擇一轉接：

| 推薦優先級 | 套件／方案 | NuGet 套件 ID | 支援後端與底層機制 | 內建自動續租（Watchdog） | 適用情境 |
| :--- | :--- | :--- | :--- | :---: | :--- |
| **首選（通用）** | **DistributedLock** (`Medallion.Threading`) | `DistributedLock.Core` 搭配：<br/>• `DistributedLock.Redis`<br/>• `DistributedLock.Postgres`<br/>• `DistributedLock.SqlServer`<br/>• `DistributedLock.MySql`<br/>• `DistributedLock.AzureBlobs`<br/>• `DistributedLock.ZooKeeper`<br/>• `DistributedLock.FileSystem` | • **Redis**（支援單節點與多節點 Redlock Quorum）<br/>• **PostgreSQL**（Advisory Locks）<br/>• **SQL Server**（`sp_getapplock`）<br/>• **MySQL**（`GET_LOCK`）<br/>• **Azure Blob**（Blob Leases）<br/>• **ZooKeeper**／**FileSystem** | 是 | **最推薦**。若系統已有 PostgreSQL 或 SQL Server，可直接沿用資料庫鎖而**無須另架 Redis**；一套約 15 行轉接器即可通吃全部後端。 |
| **次選（純 Redis 高可用）** | **RedLock.net** | `RedLockNet.SERedis` | **Redis**（多主節點 Quorum Redlock 演算法） | 是 | 團隊原本就採用 `RedLock.net` 與多台獨立 Redis Master 節點。 |
| **輕量自訂** | **StackExchange.Redis**（原生實作） | `StackExchange.Redis` | **Redis**（`StringSetAsync(..., When.NotExists)` ＋ Lua token 驗簽 `DEL`） | 否 | 已有單機／主從 Redis、臨界區極短（毫秒級），且不想引入額外第三方鎖套件。 |
| **平台／宿主框架** | 既有系統鎖（如 Dapr Lock API 或企業內部鎖框架） | 依宿主系統 | 由宿主既有基礎設施決定 | 視實作 | 宿主系統已統一封裝分散式鎖服務時，直接寫薄轉接器對接 `IDistributedLock` 即可。 |

#### 範例 C（首選）：對接 `DistributedLock`（`Medallion.Threading`）通用適配器

透過 `DistributedLock.Core` 的 `IDistributedLockProvider`，約 15 行即可讓 `Seqodometer` 無痛使用 Redis、PostgreSQL Advisory Lock、SQL Server `sp_getapplock` 等多種分散式鎖後端（並自動獲得 Watchdog 續租保護）：

```csharp
public sealed class MedallionDistributedLockAdapter(
    Medallion.Threading.IDistributedLockProvider provider) : Seqodometer.IDistributedLock
{
    public async Task<IDistributedLockHandle?> TryAcquireAsync(
        string name, TimeSpan timeout = default, CancellationToken ct = default)
    {
        var handle = await provider.CreateLock(name).TryAcquireAsync(timeout, ct);
        return handle is null ? null : new HandleWrapper(handle);
    }

    private sealed class HandleWrapper(IAsyncDisposable inner) : IDistributedLockHandle
    {
        public ValueTask DisposeAsync() => inner.DisposeAsync();
    }
}
```

#### 範例 D（原生 Redis 輕量參考）：引用端以 `StackExchange.Redis` 實作 `IDistributedLock`

若不想引入第三方鎖套件，亦可直接傳入專屬租期參數 `TimeSpan lockExpiry`（完全獨立於核心的 `SeqodometerLockingOptions`）實作輕量 Redis 鎖：

```csharp
public sealed class RedisDistributedLock(IConnectionMultiplexer redis, TimeSpan lockExpiry) : IDistributedLock
{
    private const string UnlockLua = """
        if redis.call('get', KEYS[1]) == ARGV[1] then
            return redis.call('del', KEYS[1])
        else
            return 0
        end
        """;

    public async Task<IDistributedLockHandle?> TryAcquireAsync(
        string name, TimeSpan timeout = default, CancellationToken ct = default)
    {
        var db = redis.GetDatabase();
        var token = Guid.NewGuid().ToString("N");
        var deadline = DateTimeOffset.UtcNow + timeout;

        while (true)
        {
            if (await db.StringSetAsync(name, token, lockExpiry, When.NotExists))
                return new RedisLockHandle(db, name, token);

            if (DateTimeOffset.UtcNow >= deadline) return null;
            await Task.Delay(Random.Shared.Next(10, 40), ct);
        }
    }

    private sealed class RedisLockHandle(IDatabase db, string key, string token) : IDistributedLockHandle
    {
        public async ValueTask DisposeAsync()
            => await db.ScriptEvaluateAsync(UnlockLua, [key], [token]);
    }
}
```

> 註：原生 `SET NX PX` 實作不包含後台自動續租（Watchdog）；若取號期間可能遭遇資料庫慢查詢或鎖定時間較長的建列操作，優先建議採用範例 C 的 `DistributedLock`（`Medallion.Threading`）或 `RedLockNet.SERedis`。

---

## 5. 核心介面與領域模型規格（Core Contracts, Class Diagram & Sequence Diagram）

### 5.1 核心類別與介面關係圖

```mermaid
classDiagram
    direction TB

    class SequenceCounterKey {
        <<record struct>>
        +string Name
        +string? Period
        +string? Scope
    }

    class ISequenceCounterRepository {
        <<interface>>
        +bool IsNativelyAtomic
        +TryNextAsync(SequenceCounterKey key, long? maxValue, CancellationToken ct) Task~long?~
    }

    class ISerialDefinitionRepository {
        <<interface>>
        +FindAsync(string name, string? scope, CancellationToken ct) Task~SerialDefinition?~
        +GetListAsync(string? scope, CancellationToken ct) IReadOnlyList~SerialDefinition~
        +SaveAsync(SerialDefinition definition, string? scope, CancellationToken ct) Task
        +DeleteAsync(string name, string? scope, CancellationToken ct) Task~bool~
    }

    class ISerialDefinitionSource {
        <<interface>>
        +FindAsync(string name, CancellationToken ct) Task~SerialDefinition?~
        +GetListAsync(CancellationToken ct) IReadOnlyList~SerialDefinition~
    }

    class IDistributedLock {
        <<interface>>
        +TryAcquireAsync(string name, TimeSpan timeout, CancellationToken ct) Task~IDistributedLockHandle?~
    }

    class IDistributedLockHandle {
        <<interface>>
        +DisposeAsync() ValueTask
    }

    class ISerialScopeAccessor {
        <<interface>>
        +string? CurrentScope
    }

    class ISerialClock {
        <<interface>>
        +GetNowAsync(CancellationToken ct) ValueTask~DateTimeOffset~
    }

    class IContextValueSource {
        <<interface>>
        +ResolveAsync(SerialValueContext context, CancellationToken ct) Task~SerialValue~
    }

    class IListableContextValueSource {
        <<interface>>
        +ListAsync(SerialValueQuery query, CancellationToken ct) Task~SerialValueListResult~
    }

    class ISerialDispenserFactory {
        <<interface>>
        +GetAsync(string name, CancellationToken ct) Task~ISerialDispenser~
        +FindAsync(string name, CancellationToken ct) Task~ISerialDispenser?~
    }

    class ISerialDispenser {
        <<interface>>
        +string Name
        +SerialTemplate Template
        +NextAsync(IReadOnlyDictionary~string, object~ inputs, CancellationToken ct) Task~string~
    }

    class ISerialDispenserManager {
        <<interface>>
        +GetCatalogAsync(CancellationToken ct) Task~SerialCatalog~
        +ListValuesAsync(string source, SerialValueQuery query, CancellationToken ct) Task~SerialValueListResult~
        +ValidateAsync(SerialDefinition definition, CancellationToken ct) Task~SerialValidationResult~
        +SaveAsync(SerialDefinition definition, CancellationToken ct) Task
        +DeleteAsync(string name, CancellationToken ct) Task~SerialDeleteOutcome~
        +ListAsync(CancellationToken ct) IReadOnlyList~SerialDispenserInfo~
        +GetAsync(string name, CancellationToken ct) Task~SerialDispenserInfo?~
    }

    class ISequenceCodeGenerator {
        <<interface>>
        +NextAsync(string name, CancellationToken ct) Task~string~
    }

    class SerialTemplate {
        +long Capacity
        +long StartOffset
        +SequencePeriod Period
        +string StructureHash
        +CounterName(IReadOnlyDictionary~string,SerialValue~ fields) string
        +PeriodOf(DateTimeOffset date) string?
        +Render(DateTimeOffset date, IReadOnlyDictionary~string,SerialValue~ fields, long offset) string
    }

    IListableContextValueSource --|> IContextValueSource
    SerialDispenserFactory ..|> ISerialDispenserFactory
    SerialDispenser ..|> ISerialDispenser
    SerialDispenserManager ..|> ISerialDispenserManager
    SequenceCodeGenerator ..|> ISequenceCodeGenerator

    SerialDispenserFactory --> SerialDefinitionResolver : "讀取 S->G->C->D 生效定義"
    SerialDispenserFactory --> SerialTemplateCache : "快取不可變 SerialTemplate"
    SerialDispenserFactory --> SerialDispenser : "建構當次句柄"
    SerialDispenser --> SerialTemplate : "混合基數分解與渲染"
    SerialDispenser --> ISequenceCounterRepository : "TryNextAsync(key, maxValue)"
    SerialDispenser --> IDistributedLock : "計數遞增互斥鎖 (非原生原子時)"
    SerialDispenser --> ISerialClock : "單次時間快照"
    SerialDispenser --> ISerialScopeAccessor : "取得 CurrentScope"
    SerialDispenser --> IContextValueSource : "動態欄位取值"

    SerialDispenserManager --> SerialDefinitionResolver : "列出與計算來源狀態"
    SerialDispenserManager --> ISerialDefinitionRepository : "寫入與刪除整棵定義"
    SerialDispenserManager --> IDistributedLock : "定義寫入與快取失效鎖"
    SerialDispenserManager --> ISerialScopeAccessor : "決定目標層"
    SerialDefinitionResolver --> ISerialDefinitionRepository : "查詢 S 與 G 層"
    SerialDefinitionResolver --> ISerialDefinitionSource : "查詢外部/組態 C 層"
    SequenceCodeGenerator --> ISequenceCounterRepository : "TryNextAsync"
    SequenceCodeGenerator --> IDistributedLock : "計數遞增互斥鎖 (非原生原子時)"
    SequenceCodeGenerator --> ISerialClock : "單次時間快照"
    IDistributedLock --> IDistributedLockHandle : "成功時回傳釋放句柄"
```

### 5.2 執行期取號與定義管理互動時序圖

```mermaid
sequenceDiagram
    autonumber
    actor Caller as "應用服務 (Caller)"
    participant Fac as "ISerialDispenserFactory"
    participant Res as "SerialDefinitionResolver"
    participant DefRepo as "ISerialDefinitionRepository"
    participant DefSrc as "ISerialDefinitionSource"
    participant Clock as "ISerialClock"
    participant VS as "IContextValueSource"
    participant Tpl as "SerialTemplate"
    participant Lock as "IDistributedLock"
    participant CntRepo as "ISequenceCounterRepository"
    participant Mgr as "ISerialDispenserManager"

    rect rgb(240, 248, 255)
        Note over Caller,CntRepo: 場景 A：高頻取號流程
        Caller->>Fac: GetAsync("work-order")
        Fac->>Res: ResolveEffectiveAsync("work-order")
        Res->>DefRepo: FindAsync("work-order", scope) & FindAsync("work-order", null)
        Note right of Res: 命中快取優先返回；若 S/G 皆無定義則續查 C 層 DefSrc 與 D 層預設
        DefRepo-->>Res: S/G Layer Result (or null)
        opt S 與 G 層皆未命中
            Res->>DefSrc: FindAsync("work-order")
            DefSrc-->>Res: C Layer Definition (or null -> D 層)
        end
        Res-->>Fac: Effective SerialDefinition
        Fac-->>Caller: ISerialDispenser (持有已編譯快取的 SerialTemplate)

        Caller->>Fac: dispenser.NextAsync(inputs)
        Fac->>Clock: GetNowAsync() [單次時間快照]
        Clock-->>Fac: now (DateTimeOffset)
        Fac->>VS: ResolveAsync(SerialValueContext)
        VS-->>Fac: SerialValue(Key: "machine-01", Text: "M07")
        Fac->>Tpl: CounterName(fields) & PeriodOf(now)
        Tpl-->>Fac: "sn:work-order:a1b2c3d4:9f8e..." & "2026-10-12"
        alt CntRepo.IsNativelyAtomic == false
            Fac->>Lock: TryAcquireAsync("seq:cnt:...", AcquireTimeout)
            Lock-->>Fac: IDistributedLockHandle
            Fac->>CntRepo: TryNextAsync(key, maxValue: Capacity - StartOffset)
        else 原生單指令原子倉儲免鎖直通
            Fac->>CntRepo: TryNextAsync(key, maxValue: Capacity - StartOffset)
        end
        alt 未達容量上限
            CntRepo-->>Fac: ordinal = 1
            opt 已取得分散式鎖句柄
                Fac->>Lock: handle.DisposeAsync()
            end
            Fac->>Tpl: Render(now, fields, StartOffset + ordinal - 1)
            Tpl-->>Fac: "20261012-TPE-M07-A001"
            Fac-->>Caller: 回傳編號
        else 已達容量上限 (回傳 null)
            CntRepo-->>Fac: null (未消耗計數)
            opt 已取得分散式鎖句柄
                Fac->>Lock: handle.DisposeAsync()
            end
            Fac-->>Caller: 拋出 SerialExhaustedException
        end
    end

    rect rgb(255, 248, 240)
        Note over Caller,Mgr: 場景 B：後台驗證預覽與存檔流程
        Caller->>Mgr: ValidateAsync(definition)
        Mgr->>Tpl: SerialDefinitionValidator + Render 3 samples
        Mgr-->>Caller: SerialValidationResult (Errors, Capacity, Samples)
        Caller->>Mgr: SaveAsync(definition)
        Mgr->>Lock: TryAcquireAsync("seq:def:...", AcquireTimeout)
        Lock-->>Mgr: IDistributedLockHandle
        Mgr->>DefRepo: SaveAsync(definition, scope)
        DefRepo-->>Mgr: 完成儲存並使定義快取失效
        Mgr->>Lock: handle.DisposeAsync()
    end
```

### 5.3 核心 C# 契約定義（`Seqodometer.Abstractions`）

#### 5.3.1 倉儲隔離埠（Ports）

```csharp
namespace Seqodometer;

/// <summary>識別一條計數序列的純值物件（無主鍵、無 Entity 概念）。</summary>
/// <param name="Name">序列鍵名，長度上限為 <see cref="SequenceNumberLimits.NameLength"/>（128）。</param>
/// <param name="Period">重設期間鍵（例如 "2027"、"2027-10-12"）；不分期間為 <c>null</c>。</param>
/// <param name="Scope">隔離範疇（例如租戶碼或廠區碼）；全域／單一範疇為 <c>null</c>。</param>
public readonly record struct SequenceCounterKey(
    string Name,
    string? Period = null,
    string? Scope = null);

/// <summary>計數器倉儲埠：僅表達原子遞增與上限守門，不假設任何底層儲存結構。</summary>
public interface ISequenceCounterRepository
{
    /// <summary>
    /// 指示實作端是否在單一儲存命令內即具備跨實例線性化原子檢驗與遞增能力（例如 Redis Lua 或單 SQL RETURNING）。
    /// 回傳 <c>true</c> 時，發號門面可安全略過外部 <see cref="IDistributedLock"/> 鎖定；預設為 <c>false</c>。
    /// </summary>
    bool IsNativelyAtomic => false;

    /// <summary>
    /// 原子遞增並回傳當期下一個序號（從 1 起算）。
    /// 若指定 <paramref name="maxValue"/> 且目前已達或超過該上限，不得遞增、不消耗號碼，並回傳 <c>null</c>。
    /// </summary>
    Task<long?> TryNextAsync(
        SequenceCounterKey key,
        long? maxValue = null,
        CancellationToken ct = default);
}

/// <summary>發號機定義倉儲埠：直接以完整的 <see cref="SerialDefinition"/> 進行讀寫與管理。</summary>
public interface ISerialDefinitionRepository
{
    /// <summary>讀取指定範疇層本身（不含跨層繼承）的單台發號機定義。</summary>
    Task<SerialDefinition?> FindAsync(string name, string? scope = null, CancellationToken ct = default);

    /// <summary>列出指定範疇層本身的所有發號機定義。</summary>
    Task<IReadOnlyList<SerialDefinition>> GetListAsync(string? scope = null, CancellationToken ct = default);

    /// <summary>在指定範疇層新增或整棵覆蓋儲存一台發號機定義。</summary>
    Task SaveAsync(SerialDefinition definition, string? scope = null, CancellationToken ct = default);

    /// <summary>刪除指定範疇層的發號機定義；存在並刪除回傳 <c>true</c>，否則回傳 <c>false</c>。</summary>
    Task<bool> DeleteAsync(string name, string? scope = null, CancellationToken ct = default);
}

/// <summary>序列名稱與期間欄位的建議最大寬度常數。</summary>
public static class SequenceNumberLimits
{
    public const int NameLength = 128;
    public const int PeriodLength = 64;
}
```

#### 5.3.2 外部定義來源、分散式鎖、環境與格式化隔離埠

```csharp
namespace Seqodometer;

/// <summary>外部／組態（C 層）唯讀發號機定義來源埠；可由字典、JSON 或組態系統橋接實作。</summary>
public interface ISerialDefinitionSource
{
    Task<SerialDefinition?> FindAsync(string name, CancellationToken ct = default);
    Task<IReadOnlyList<SerialDefinition>> GetListAsync(CancellationToken ct = default);
}

/// <summary>跨實例互斥分散式鎖句柄；釋放句柄即釋放該臨界區資源鎖。</summary>
public interface IDistributedLockHandle : IAsyncDisposable
{
}

/// <summary>分散式鎖抽象埠：保護定義寫入與非原生原子計數遞增之跨節點臨界區。</summary>
public interface IDistributedLock
{
    /// <summary>嘗試於指定逾時時間內取得資源鎖；無法取得時回傳 <c>null</c>。</summary>
    Task<IDistributedLockHandle?> TryAcquireAsync(
        string name,
        TimeSpan timeout = default,
        CancellationToken ct = default);
}

/// <summary>
/// 鎖定機制純 POCO 呼叫端選項（核心內建，無外部 IOptions 相依）。
/// 僅包含與後端無關之鎖鍵前綴、取得逾時與叢集安全檢核；鎖租期（TTL）／自動續租與重試間隔由各外部鎖適配器自行管理。
/// </summary>
public sealed class SeqodometerLockingOptions
{
    public string KeyPrefix { get; set; } = "seq:";
    public TimeSpan AcquireTimeout { get; set; } = TimeSpan.FromSeconds(5);

    /// <summary>設為 true 時，若實際啟用之 IDistributedLock 仍為單機 LocalDistributedLock，啟動階段立即快速失敗。</summary>
    public bool RequireDistributedLock { get; set; }
}

/// <summary>提供當前操作所屬的隔離範疇識別（例如租戶、組織或站點代碼）；未設定時回傳 <c>null</c>。</summary>
public interface ISerialScopeAccessor
{
    string? CurrentScope { get; }
}

/// <summary>提供取號當下的時間（已換算至目標時區），確保期間推導與編號日期使用同一時間快照。</summary>
public interface ISerialClock
{
    ValueTask<DateTimeOffset> GetNowAsync(CancellationToken ct = default);
}

/// <summary>結構化驗證錯誤項目（語系無關的穩定錯誤代碼與格式參數）。</summary>
public sealed record SerialValidationError(
    string Code,
    IReadOnlyList<object?> Arguments);

/// <summary>將結構化驗證錯誤轉為人類可讀訊息的格式化埠（核心內建 en 與 zh-Hant）。</summary>
public interface ISerialMessageFormatter
{
    string Format(SerialValidationError error);
}
```

#### 5.3.3 領域模型與 JSON 契約

```csharp
using System.Text.Json.Serialization;

namespace Seqodometer;

/// <summary>計數重設期間。於任何 JsonSerializerOptions 下皆以 camelCase 字串序列化。</summary>
[JsonConverter(typeof(JsonCamelCaseEnumConverter<SequencePeriod>))]
public enum SequencePeriod
{
    None,
    Year,
    Month,
    Day,
}

/// <summary>計數盤種類。</summary>
[JsonConverter(typeof(JsonCamelCaseEnumConverter<DiskKind>))]
public enum DiskKind
{
    Digit,
    Alpha,
    Custom,
}

/// <summary>發號機格式片段基底模型（type 鑑別欄位可位於 JSON 物件任意位置）。</summary>
[JsonConverter(typeof(SerialSegmentJsonConverter))]
public abstract record SerialSegment;

public sealed record LiteralSegment(string Text) : SerialSegment;
public sealed record DateSegment(string Format) : SerialSegment;
public sealed record FieldSegment(string Source, bool InKey = false) : SerialSegment;

public sealed record DiskSegment(
    DiskKind Kind,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    IReadOnlyList<string>? Symbols = null) : SerialSegment
{
    public static DiskSegment Digit { get; } = new(DiskKind.Digit);
    public static DiskSegment Alpha { get; } = new(DiskKind.Alpha);
    public static DiskSegment Custom(params string[] symbols) => new(DiskKind.Custom, symbols);
    public static DiskSegment CustomChars(string symbols)
        => new(DiskKind.Custom, [.. (symbols ?? string.Empty).Select(c => c.ToString())]);
}

/// <summary>一台發號機的完整定義（前後端 API 契約與儲存層共用此模型）。</summary>
public sealed record SerialDefinition
{
    public const int MaxNameLength = 64;
    public const int MaxDisplayNameLength = 128;

    public required string Name { get; init; }
    public string? DisplayName { get; init; }
    public IReadOnlyList<SerialSegment> Segments { get; init; } = [];
    public SequencePeriod? Period { get; init; }
    public string? Start { get; init; }
}

/// <summary>靜態樣板流水號的序列定義與溢位策略。</summary>
public sealed record SequenceDefinition(string Name, string Template);

public enum SequenceOverflow
{
    Widen,
    Throw,
}
```

#### 5.3.4 欄位值來源與查詢契約

```csharp
namespace Seqodometer;

/// <summary>欄位值來源回傳結果：Key 參與計數分桶，Text 印製於單號字串。</summary>
public sealed record SerialValue(string Key, string Text)
{
    public SerialValue(string text) : this(text, text) { }
}

public sealed record SerialValueOption(string Key, string Text, string? DisplayName = null);
public sealed record SerialCodeSetMember(string Key, string Text, string? DisplayName = null);

public enum SerialValueSourceKind
{
    CodeSet,
    ContextValue,
}

/// <summary>值來源清單分頁查詢請求（專屬於發號機值清單，避免綁定泛用分頁套件）。</summary>
public sealed record SerialValueQuery(string? Keyword = null, int Skip = 0, int Take = 20)
{
    public const int MaxTake = 100;
}

public sealed record SerialValueListResult(IReadOnlyList<SerialValueOption> Items, int TotalCount);

/// <summary>取號當下傳入值來源的純上下文物件（不暴露 IServiceProvider）。</summary>
public sealed record SerialValueContext(
    string DispenserName,
    string Source,
    IReadOnlyDictionary<string, object?> Inputs,
    string? Scope,
    DateTimeOffset Now)
{
    public bool TryGetInput<T>(out T value, string? name = null);
    public T GetRequiredInput<T>(string? name = null);
}

/// <summary>動態情境值來源介面（支援建構子 DI 注入或純 C# 工廠委派建立）。</summary>
public interface IContextValueSource
{
    Task<SerialValue> ResolveAsync(SerialValueContext context, CancellationToken ct = default);
}

/// <summary>支援後台管理端分頁挑選候選值的動態值來源擴充介面。</summary>
public interface IListableContextValueSource : IContextValueSource
{
    Task<SerialValueListResult> ListAsync(SerialValueQuery query, CancellationToken ct = default);
}
```

#### 5.3.5 公開服務門面與例外契約

```csharp
namespace Seqodometer;

public interface ISequenceCodeGenerator
{
    Task<string> NextAsync(string name, CancellationToken ct = default);
}

public interface ISerialDispenserFactory
{
    Task<ISerialDispenser> GetAsync(string name, CancellationToken ct = default);
    Task<ISerialDispenser?> FindAsync(string name, CancellationToken ct = default);
}

public interface ISerialDispenser
{
    string Name { get; }
    Task<string> NextAsync(IReadOnlyDictionary<string, object?>? inputs = null, CancellationToken ct = default);
}

public interface ISerialDispenserManager
{
    Task<SerialCatalog> GetCatalogAsync(CancellationToken ct = default);
    Task<SerialValueListResult> ListValuesAsync(string source, SerialValueQuery query, CancellationToken ct = default);
    Task<SerialValidationResult> ValidateAsync(SerialDefinition definition, CancellationToken ct = default);
    Task SaveAsync(SerialDefinition definition, CancellationToken ct = default);
    Task<SerialDeleteOutcome> DeleteAsync(string name, CancellationToken ct = default);
    Task<IReadOnlyList<SerialDispenserInfo>> ListAsync(CancellationToken ct = default);
    Task<SerialDispenserInfo?> GetAsync(string name, CancellationToken ct = default);
}

public sealed record SerialCatalog(
    IReadOnlyList<SerialDiskOption> Disks,
    IReadOnlyList<SerialValueSourceInfo> ValueSources,
    IReadOnlyList<SequencePeriod> Periods);

public sealed record SerialDiskOption(DiskKind Kind, IReadOnlyList<string>? Symbols);

public sealed record SerialValueSourceInfo(
    string Name,
    string? DisplayName,
    SerialValueSourceKind Kind,
    bool IsListable,
    IReadOnlyList<SerialValueOption>? Members);

public sealed record SerialValidationResult(
    IReadOnlyList<SerialValidationError> Errors,
    IReadOnlyList<string> Messages,
    long? Capacity,
    IReadOnlyList<string> Samples)
{
    public bool IsValid => Errors.Count == 0;
}

public enum SerialDispenserOrigin { Own, Inherited, Overridden }
public enum SerialDeleteOutcome { NotFound, Deleted, RevertedToInherited, Inherited }
public sealed record SerialDispenserInfo(SerialDefinition Definition, SerialDispenserOrigin Origin);
```

### 5.4 JSON 契約範例與快速上手整合模式

#### 前後端共通結構化 JSON 定義範例

```json
{
  "name": "work-order",
  "displayName": "工單編號",
  "segments": [
    { "type": "date", "format": "yyyyMMdd" },
    { "type": "literal", "text": "-" },
    { "type": "field", "source": "plant" },
    { "type": "literal", "text": "-" },
    { "type": "field", "source": "machine", "inKey": true },
    { "type": "literal", "text": "-" },
    { "type": "disk", "kind": "alpha" },
    { "type": "disk", "kind": "digit" },
    { "type": "disk", "kind": "digit" },
    { "type": "disk", "kind": "digit" }
  ],
  "start": "A001"
}
```

#### 四種下游接線模式（無容器純 C# ＋ DI Fluent Builder）

```csharp
// 模式 1：純 C# 無容器啟動（Zero-DI Pure BCL，僅需安裝 Seqodometer）
await using var runtime = SeqodometerRuntime.Create(o =>
{
    o.ConfigureSequence("member", "M-{yyyy}-{seq:4}");
    o.AddCodeSet<OrderType>("order-type", "單據類型", t => t == OrderType.Sale ? "S" : "R");
    o.AddContextValue("machine", "機台代號", () => new MachineValueSource());
    o.UseDefinitionSource(new DictionarySerialDefinitionSource(seedDefinitions));
    o.UseInMemoryStores();
});
var orderCode = await runtime.CodeGenerator.NextAsync("member");

// 模式 2：DI 容器開箱即用（單機原型／單元測試，加裝 Seqodometer.Extensions.DependencyInjection）
services.AddSeqodometer(o => o
    .DefineSequence("member", "M-{yyyy}-{seq:4}")
    .AddCodeSet<OrderType>("order-type", "單據類型", t => t == OrderType.Sale ? "S" : "R")
    .AddContextValue<MachineValueSource>("machine", "機台代號")
    .UseInMemoryStores());

// 模式 3：多實例正式環境（自訂 Redis／Dapper ＋ 宿主 IDistributedLock ＋ 叢集防呆檢核）
services.AddSeqodometer(o => o
    .AddContextValue<MachineValueSource>("machine", "機台代號")
    .UseCounterRepository<RedisSequenceCounterRepository>()
    .UseDefinitionRepository<DapperSerialDefinitionRepository>()
    .UseDistributedLock<RedisDistributedLock>(l => l.RequireDistributedLock = true)
    .UseDefinitionCache(TimeSpan.FromMinutes(5)));

// 模式 4：安裝選配 Seqodometer.EntityFrameworkCore 橋接套件（可搭配 DI 或於純 C# 中手動傳入 Repository）
services.AddSeqodometer(o => o
    .DefineSequence("invoice", "INV-{yyyy}{MM}-{seq:5}")
    .AddContextValue<MachineValueSource>("machine", "機台代號")
    .UseDistributedLock<RedisDistributedLock>(l => l.RequireDistributedLock = true))
    .AddSeqodometerEntityFrameworkCore<AppDbContext>(ef =>
    {
        ef.CounterTableName = "seqodometer_counters";
        ef.DefinitionTableName = "seqodometer_definitions";
    });
```

---

## 6. 儲存庫目錄結構、開發里程碑與測試驗證計畫（Project Layout, Roadmap & Verification Plan）

### 6.1 開源儲存庫目錄結構

實體目錄維持扁平 `src/`（4 個發行套件位於同一層級），以維持最單純的 `<ProjectReference>`、CI `dotnet pack` 與 `Directory.Build.props` 繼承規則；同時於 `Seqodometer.sln` 內使用邏輯 Solution Folders 分組（`Core`：`Seqodometer.Abstractions`、`Seqodometer`；`Hosting`：`Seqodometer.Extensions.DependencyInjection`；`Storage`：`Seqodometer.EntityFrameworkCore`）。

```text
Seqodometer/
├── .editorconfig
├── .gitignore
├── Directory.Build.props                    # 統一 net10.0、Nullable、XML Docs、NuGet 中繼資料
├── Directory.Packages.props                 # 集中式套件版本管理 (CPM)
├── global.json                              # 鎖定 .NET 10 SDK
├── README.md
├── Seqodometer.sln
├── docs/
│   └── ARCHITECTURE_PLAN.md                 # 本架構設計與實作計畫書
├── src/
│   ├── Seqodometer.Abstractions/
│   │   ├── Seqodometer.Abstractions.csproj
│   │   ├── Codes/
│   │   │   ├── ISequenceCodeGenerator.cs
│   │   │   ├── SequenceDefinition.cs
│   │   │   └── SequenceOverflow.cs
│   │   ├── Counters/
│   │   │   ├── ISequenceCounterRepository.cs
│   │   │   ├── SequenceCounterKey.cs
│   │   │   └── SequenceNumberLimits.cs
│   │   ├── Dispensers/
│   │   │   ├── ISerialDispenser.cs
│   │   │   ├── ISerialDispenserFactory.cs
│   │   │   ├── ISerialDispenserManager.cs
│   │   │   ├── SerialCatalog.cs
│   │   │   └── SerialExceptions.cs
│   │   ├── Model/
│   │   │   ├── JsonCamelCaseEnumConverter.cs
│   │   │   ├── SerialDefinition.cs
│   │   │   ├── SerialJson.cs
│   │   │   └── SerialSegment.cs
│   │   ├── Ports/
│   │   │   ├── IDistributedLock.cs
│   │   │   ├── ISerialClock.cs
│   │   │   ├── ISerialDefinitionRepository.cs
│   │   │   ├── ISerialDefinitionSource.cs
│   │   │   ├── ISerialMessageFormatter.cs
│   │   │   └── ISerialScopeAccessor.cs
│   │   └── ValueSources/
│   │       ├── IContextValueSource.cs
│   │       ├── SerialValue.cs
│   │       ├── SerialValueContext.cs
│   │       └── SerialValueQuery.cs
│   │
│   ├── Seqodometer/
│   │   ├── Seqodometer.csproj                 # 0 外部 NuGet 相依（僅 net10.0 BCL）
│   │   ├── Codes/
│   │   │   ├── SequenceCodeGenerator.cs
│   │   │   ├── SequenceTemplate.cs
│   │   │   └── SeqodometerSequenceOptions.cs
│   │   ├── Counters/
│   │   │   └── CasSequenceCounterRepositoryBase.cs
│   │   ├── Defaults/
│   │   │   ├── AsyncLocalSerialScopeAccessor.cs
│   │   │   ├── InMemorySequenceCounterRepository.cs
│   │   │   ├── InMemorySerialDefinitionRepository.cs
│   │   │   └── SystemSerialClock.cs
│   │   ├── Dispensers/
│   │   │   ├── SerialDispenser.cs
│   │   │   ├── SerialDispenserFactory.cs
│   │   │   ├── SerialDispenserManager.cs
│   │   │   └── SerialTemplateCache.cs
│   │   ├── Layers/
│   │   │   ├── CachingSerialDefinitionRepository.cs
│   │   │   ├── DictionarySerialDefinitionSource.cs
│   │   │   ├── JsonSerialDefinitionSource.cs
│   │   │   └── SerialDefinitionResolver.cs
│   │   ├── Localization/
│   │   │   ├── EmbeddedSerialMessageFormatter.cs
│   │   │   └── Resources/
│   │   │       ├── en.json
│   │   │       └── zh-Hant.json
│   │   ├── Locking/
│   │   │   ├── LocalDistributedLock.cs
│   │   │   └── SeqodometerLockingOptions.cs
│   │   ├── Model/
│   │   │   ├── SerialDefinitionValidator.cs
│   │   │   └── SerialTemplate.cs
│   │   ├── Runtime/
│   │   │   ├── SeqodometerRuntime.cs
│   │   │   └── SeqodometerRuntimeOptions.cs
│   │   └── ValueSources/
│   │       ├── SerialValueInputs.cs
│   │       └── SerialValueSourceRegistry.cs
│   │
│   ├── Seqodometer.Extensions.DependencyInjection/
│   │   ├── Seqodometer.Extensions.DependencyInjection.csproj
│   │   ├── ConfigurationSerialDefinitionSource.cs
│   │   ├── SeqodometerBuilder.cs
│   │   ├── SeqodometerConfigurationOptions.cs
│   │   ├── SeqodometerLockingOptionsPostConfigure.cs
│   │   ├── SeqodometerOptionsValidator.cs
│   │   └── SeqodometerServiceCollectionExtensions.cs
│   │
│   └── Seqodometer.EntityFrameworkCore/
│       ├── Seqodometer.EntityFrameworkCore.csproj
│       ├── Accessors/
│       │   ├── DefaultDbContextAccessor.cs
│       │   ├── ISeqodometerDbContextAccessor.cs
│       │   └── SeqodometerDbKind.cs
│       ├── Counters/
│       │   ├── EfCoreSequenceCounterRepository.cs
│       │   └── SequenceCounterRow.cs
│       ├── Definitions/
│       │   ├── EfCoreSerialDefinitionRepository.cs
│       │   └── SerialDefinitionRow.cs
│       └── Extensions/
│           ├── SeqodometerEfCoreModelBuilderExtensions.cs
│           ├── SeqodometerEfCoreOptions.cs
│           └── SeqodometerEfCoreServiceCollectionExtensions.cs
│
└── tests/
    ├── Seqodometer.Tests/
    │   ├── Seqodometer.Tests.csproj
    │   ├── Architecture/
    │   │   └── PackageBoundaryTests.cs
    │   ├── Codes/
    │   │   └── SequenceTemplateAndCodeTests.cs
    │   ├── Dispensers/
    │   │   ├── DistributedLockConcurrencyTests.cs
    │   │   ├── SerialDefinitionResolverTests.cs
    │   │   └── SerialDispenserInMemoryTests.cs
    │   ├── Localization/
    │   │   └── SerialMessageFormatterTests.cs
    │   ├── Model/
    │   │   ├── SerialDefinitionAndJsonTests.cs
    │   │   └── SerialTemplateTests.cs
    │   └── Runtime/
    │       └── SeqodometerRuntimeTests.cs
    │
    ├── Seqodometer.Extensions.DependencyInjection.Tests/
    │   ├── Seqodometer.Extensions.DependencyInjection.Tests.csproj
    │   ├── DiRegistrationAndConfigurationTests.cs
    │   └── RequireDistributedLockValidationTests.cs
    │
    └── Seqodometer.EntityFrameworkCore.Tests/
        ├── Seqodometer.EntityFrameworkCore.Tests.csproj
        ├── EfCoreSqliteCounterTests.cs
        ├── EfCoreSqliteDispenserTests.cs
        └── EfCoreTransactionRollbackTests.cs
```

### 6.2 開發里程碑（Implementation Roadmap）

| 階段 | 工作項目 | 關鍵交付物 |
| :--- | :--- | :--- |
| **Phase 1：基礎骨架與抽象契約** | 建立方案組態（`global.json`、`Directory.Build.props`、`Directory.Packages.props`），完成 `Seqodometer.Abstractions` 所有介面（含 `IDistributedLock`、`ISerialDefinitionSource`、`IsNativelyAtomic`）、領域片段模型、例外與 JSON 轉換器。 | `Seqodometer.Abstractions.csproj` 編譯零警告通過。 |
| **Phase 2：無狀態核心領域引擎** | 實作 `SerialTemplate`（混合基數分解、DFS `ParseOffset`、`StructureHash`）、`SequenceTemplate`、`SerialDefinitionValidator` 與雙語訊息格式化器。 | 純領域單元測試全數綠燈。 |
| **Phase 3：純 BCL 執行期、四階解析與單機鎖** | 實作 `SerialDefinitionResolver`（`S → G → C → D`）、`CachingSerialDefinitionRepository`、`CasSequenceCounterRepositoryBase`、`LocalDistributedLock`、`Dictionary`／`Json` 定義來源、`InMemory` 倉儲及 `SeqodometerRuntime.Create`。 | 純 C# 無容器整合測試與雙套件零外部相依邊界測試通過。 |
| **Phase 4：DI 與組態宿主整合套件** | 實作 `Seqodometer.Extensions.DependencyInjection`（`SeqodometerBuilder`、`ConfigurationSerialDefinitionSource`、`IOptions` 驗證與 `RequireDistributedLock` 啟動檢核）。 | DI 註冊、多層組態覆寫與叢集防呆檢核測試通過。 |
| **Phase 5：選配 EF Core 橋接套件** | 實作 `Seqodometer.EntityFrameworkCore`（`SequenceCounterRow`、`SerialDefinitionRow`、Partial Unique Index、Savepoint 懶建列與 CAS 重試、`DbContextAccessor`），支援 DI 與手動建構。 | SQLite 多範疇整合測試、並行 24+ 執行緒測試、外層未提交交易回滾測試全數通過。 |
| **Phase 6：文件與 NuGet 打包驗證** | 補齊 `README.md` 快速入門與自訂倉儲／分散式鎖指南，驗證 `dotnet pack -c Release` 產出四個獨立 `.nupkg` 套件及其相依清單純淨度。 | 四個 `.nupkg` 套件可獨立安裝並執行。 |

### 6.3 測試與驗證計畫（Verification Plan）

1. **架構邊界守護測試（`PackageBoundaryTests`）**：
   - 以反射與組件中繼資料斷言 **`Seqodometer.Abstractions` 與 `Seqodometer` 兩者**除系統核心組件與 `System.Text.Json` 外，**皆為零第三方套件引用**（包含零 `Microsoft.Extensions.*` 相依）。
   - 斷言 `Seqodometer` 參考組件與所有公開型別簽章**不包含任何 `Microsoft.EntityFrameworkCore`、特定資料庫驅動或外部 ORM 型別**。
   - 斷言 `Seqodometer.EntityFrameworkCore` 的資料表列型別皆為 `internal`，且不強迫引用 `Seqodometer.Extensions.DependencyInjection`。
2. **里程表與樣板純函式測試（`SerialTemplateTests`、`SequenceTemplateAndCodeTests`）**：
   - 進位跨越中間常值與欄位（`A00-DOC-Z99` → `A01-DOC-A00`）、多字元自訂符號（`["AM", "PM"]`）、前綴重疊回溯 `ParseOffset`（`["A", "AB"]`）、容量乘積 `Int64` 溢位檢測。
   - 嚴格日期階層檢查、期間不可細於顯示日期、`StructureHash` 於改常值不變 vs 改盤／入鍵欄位／起始值／期間時自動分流、`CounterName` 長度永遠 $\le 128$。
   - 跨午夜／跨年時間點下，同一 `ISerialClock` 快照同步決定期間與日期字串；靜態樣板 `Widen` 自動加寬與 `Throw` 溢位拒絕。
3. **JSON 契約、無容器啟動與四階覆蓋測試（`SerialDefinitionAndJsonTests`、`SerialDefinitionResolverTests`、`SeqodometerRuntimeTests`、`DiRegistrationAndConfigurationTests`）**：
   - `type` 位於物件任意位置的反序列化、任意 `JsonSerializerOptions` 下 Enum 一律 camelCase、畸形 JSON 安全回報。
   - 驗證純 C# `SeqodometerRuntime.Create`（含 `DictionarySerialDefinitionSource`）與 DI `ConfigurationSerialDefinitionSource` 兩條路徑下，`S → G → C → D` 整棵定義取代（範疇層 6 段覆蓋全域層 10 段不混入殘留片段）、`Own / Inherited / Overridden` 來源判定、`DeleteAsync` 四種回傳結果、`ValidateAsync` 容量與前三號預覽生成表現完全一致。
4. **分散式鎖併發安全與防呆測試（`DistributedLockConcurrencyTests`、`RequireDistributedLockValidationTests`）**：
   - 模擬雙實例競態呼叫同一計數鍵，驗證非原生原子倉儲透過 `IDistributedLock`（`"seq:cnt:..."`）嚴格序列化且寫入鎖（`"seq:def:..."`）互斥保護；取得鎖逾時正確拋出 `TimeoutException`。
   - 驗證當 `ISequenceCounterRepository.IsNativelyAtomic == true` 時，高頻取號流程完全略過 `IDistributedLock.TryAcquireAsync`。
   - 驗證 `RequireDistributedLock = true` 而未替換 `LocalDistributedLock` 時，無論 `SeqodometerRuntime.Create` 或 DI 啟動階段皆立即拋出 `InvalidOperationException` 快速失敗。
5. **高並行、不消耗溢位與交易回滾測試（`EfCoreSqliteCounterTests`、`EfCoreTransactionRollbackTests`）**：
   - 以非 EF 自訂假倉儲與 `InMemory` 倉儲驗證核心邏輯完全獨立於 ORM。
   - 真實 SQLite 多連線／多範疇整合測試：24+ 並行取號不重號、不跳號；容量耗盡或靜態溢位時 `TryNextAsync` 回傳 `null` 且不推進計數；在「外層未提交交易 ＋ `IDistributedLock` ＋ `ConcurrencyToken`」交錯下驗證提交前不互相提前透支且交易失敗回滾時號碼正確收回重發。

#### 預計執行驗證指令

```powershell
dotnet build Seqodometer.sln -c Release
dotnet test Seqodometer.sln -c Release --logger "console;verbosity=normal"
dotnet pack Seqodometer.sln -c Release -o ./artifacts
```
