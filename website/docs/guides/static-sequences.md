---
title: 靜態樣板流水號（ISequenceCodeGenerator）
sidebar_position: 1
---

當某些編碼規格不需要給後台管理人員透過 UI 調整（例如會員號 `M-{yyyy}-{seq:4}`、固定批次號），可直接使用輕量的靜態樣板流水號介面 `ISequenceCodeGenerator`。

## 註冊與取號方式

在純 C# 或 DI 建構器皆支援 Fluent 宣告：

```csharp
// ASP.NET Core DI
builder.Services.AddSeqodometer(o => o
    .DefineSequence("member", "M-{yyyy}-{seq:4}")
    .DefineSequence("ticket", "TK-{yyyy}{MM}{dd}-{seq:3}", SequenceOverflow.Throw));

// 注入使用
public class MemberService(ISequenceCodeGenerator generator)
{
    public Task<string> IssueMemberNoAsync(CancellationToken ct)
        => generator.NextAsync("member", ct);
}
```

> 若傳入未註冊的名稱，`NextAsync` 會拋出 `SequenceNotFoundException`。

## 支援的佔位符

| 佔位符 | 說明 | 推導的重設期間（取最細單位） |
| :--- | :--- | :--- |
| `{yyyy}` | 四位數西曆年（如 `2026`） | `SequencePeriod.Year` |
| `{yy}` | 兩位數西曆年（如 `26`） | `SequencePeriod.Year` |
| `{MM}` | 兩位數月份（`01`–`12`） | `SequencePeriod.Month`（必須同時有 `{yyyy}` 或 `{yy}`） |
| `{dd}` | 兩位數日期（`01`–`31`） | `SequencePeriod.Day`（必須同時有年與月） |
| `{seq}` | 1-based 流水號（最小寬度 1 位） | 無日期佔位符時為 `SequencePeriod.None` |
| `{seq:N}` | 1-based 補零流水號（寬度 `N` 為 `1..19`） | 同上 |
| `{{` / `}}` | 輸出單個大括號字面字元 `{` / `}` | — |

:::warning 完整日曆階層驗證
`SequenceTemplate.Compile(...)` 在啟動／建構樣板時即會驗證日期階層完整性：例如 `"X-{MM}-{seq:4}"` 缺少 `{yyyy}`/`{yy}`、或 `"X-{yyyy}-{dd}-{seq:4}"` 缺少 `{MM}` 都會直接拋出 `FormatException`，避免跨年或跨月撞號。
:::

## 溢位策略：`Widen` vs `Throw`

| `SequenceOverflow` | 達到 `10^N - 1` 後之行為（例如 `{seq:3}` 達 `999` 後） | 計數器行為 |
| :--- | :--- | :--- |
| `Widen`（預設） | 自動擴寬位數繼續輸出 `1000`、`1001`…… | `TryNextAsync` 不受 `maxValue` 上限阻擋 |
| `Throw` | 不允許超出設定寬度，拋出 `SequenceOverflowException` | 倉儲於超過上限時拒絕遞增，保留現有值不變 |

即使寬度設為 `{seq:19}` 且策略為 `Throw`，內部計算上限亦已妥善處理 64 位元有號整數邊界（直接以 `long.MaxValue` 作為安全上限而不致溢位）。
