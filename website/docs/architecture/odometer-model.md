---
title: 混合基數里程表模型
sidebar_position: 2
---

不同於傳統只能從 1 累加補零的流水號，動態發號機（`ISerialDispenser`）將編號看成一組**片段序列（Segments）**，並將其中所有的「計數盤（`DiskSegment`）」抽取組成可即時進位的混合基數系統。

## 四種格式片段

| 型別 (`SerialSegment`) | JSON `type` | 作用 | 範例 |
| :--- | :--- | :--- | :--- |
| `LiteralSegment(Text)` | `"literal"` | 原樣輸出固定字串或分隔符號 | `"WO-"`, `"-"` |
| `DateSegment(Format)` | `"date"` | 依單次 `ISerialClock` 快照格式化日期 | `"yyyyMMdd"`, `"yyyyMM"`, `"yyyy"` |
| `FieldSegment(Source, InKey)` | `"field"` | 讀取已註冊代碼表或動態情境值；`InKey = true` 時納入計數分桶 | `new FieldSegment("machine", InKey: true)` |
| `DiskSegment(Kind, Symbols)` | `"disk"` | 計數盤位元；支援數字 `0-9`、英文 `A-Z` 與多字元 `Custom` | `DiskSegment.Alpha`, `DiskSegment.Digit` |

## 雙射進位數學與跨片段穿透

即使數字盤與英文字母盤中間夾雜 `-`、日期或欄位片段，引擎仍將所有 `DiskSegment` 抽出由右至左計算基數乘積：

```text
Capacity = |D[0]| × |D[1]| × ... × |D[k-1]|
Offset   = StartOffset + (ordinal - 1)
```

例如規則為 `[Alpha, Digit, Digit, Literal("-"), Field("dept"), Literal("-"), Alpha, Digit, Digit]` 且 `Start = "A00Z99"`：

1. 當前編號渲染為 `A00-OPS-Z99`（偏移量對應後三碼進位邊界）。
2. 下一號由右至左發生連續進位，直接穿透中間的 `-OPS-` 渲染出 **`A01-OPS-A00`**。

## 起始值 DFS 回溯與多字元歧義防呆

1. **DFS 解析起始值（`Start`）**：當自訂計數盤包含前綴重疊的多字元符號（例如盤 1 為 `["A", "AB"]` 接續數字盤），編譯器會用深度優先回溯尋找唯一對應的整數偏移量（`AB1` → `11`），而非貪婪比對失敗。
2. **多字元符號歧義驗證（`dispenser.disks.ambiguous`）**：若多組相鄰自訂計數盤的符號串接後可能產生「不同序列位置卻拼出完全相同字串」的撞號風險（例如盤 1 `["A", "AB"]` ＋ 盤 2 `["BC", "C"]` 都能拼出 `"ABC"`），`SerialTemplate` 會以精確狀態搜尋立即攔截並回傳錯誤。
3. **等長符號快速路徑**：當所有計數盤各自內部的符號長度一致（如全數字、全英文或固定寬度字詞），驗證會在 `O(k)` 時間內直接確認無歧義放行。

## 名稱字元、日期階層與 `StructureHash`

- **識別碼合法字元**：`SerialDefinition.Name` 限長 `64` 字元，僅允許 ASCII 英數字與句點 `.`、底線 `_`、連字號 `-`（`[A-Za-z0-9._-]+`），避免冒號、斜線或空白破壞 URL 路由與分散式鎖鍵。
- **日期與重設期間一致性**：顯式指定的 `Period` 不得細於 `DateSegment` 顯示的最細日曆單位（例如只顯示 `yyyyMM` 時禁止指定 `SequencePeriod.Day`），以免跨日後重新歸零發出重複編號。星期字（`ddd`/`dddd`）與時分（`HHmm`）不會被誤判為日曆「日」。
- **`StructureHash`（8 碼 SHA-256 雜湊）**：計數序列名稱格式為 `sn:{Name}:{h8}`（或加上 32 碼入鍵值雜湊 `sn:{Name}:{h8}:{k32}`）。
  - 納入雜湊：**計數盤種類與順序符號表**、**排序後的 `InKey` 欄位名**、**生效重設期間 `Period`**、**起始偏移 `StartOffset`**。
  - 忽略：**常值文字（`LiteralSegment`）**、**日期顯示格式字串（例如 `yyyyMMdd` 改成 `yyyy/MM/dd`）**、**未勾選 `InKey` 的純顯示欄位**。
  - 因此單純調整外觀分隔符號可**無縫延續既有計數**；改動盤數、分桶鍵或起號時則自動切往新序列，不致覆蓋舊計數。
