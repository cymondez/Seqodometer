---
title: 驗證錯誤碼與多語系訊息
sidebar_position: 1
---

`SerialDefinitionValidator.Validate(...)` 與 `SerialTemplate.Compile(...)` 會一次性蒐集所有結構、日期、起始值與來源錯誤，透過結構化 `SerialValidationError(Code, Arguments)` 交由 `ISerialMessageFormatter` 格式化。

內建 `EmbeddedSerialMessageFormatter` 原生提供 **英文 (`en`)** 與 **繁體中文 (`zh-Hant`)** 兩套嵌入式資源。

## 完整錯誤碼清單（共 20 項）

| 錯誤碼 (`Code`) | 繁體中文訊息（`zh-Hant`） | 英文訊息（`en`） |
| :--- | :--- | :--- |
| `dispenser.name.required` | 必須填寫發號機名稱。 | Dispenser name is required. |
| `dispenser.name.too_long` | 發號機名稱長度（`{0}`）超過上限（`{1}`）。 | Dispenser name length (`{0}`) exceeds the maximum allowed length (`{1}`). |
| `dispenser.name.invalid_chars` | 發號機名稱「`{0}`」僅允許英數字、句點（.）、底線（_）或連字號（-）。 | Dispenser name '`{0}`' may only contain ASCII letters, digits, '.', '_', or '-'. |
| `dispenser.display_name.too_long` | 顯示名稱長度（`{0}`）超過上限（`{1}`）。 | Display name length (`{0}`) exceeds the maximum allowed length (`{1}`). |
| `dispenser.segments.empty` | 發號機至少須包含一個格式片段。 | Dispenser must contain at least one segment. |
| `dispenser.disks.missing` | 發號機至少須包含一個計數盤片段。 | Dispenser must contain at least one disk segment. |
| `dispenser.disks.ambiguous` | 自訂計數盤符號表存在歧義，不同序號可能組出相同編號。 | Custom disk symbol tables are ambiguous and can render identical serial numbers for different sequence positions. |
| `dispenser.capacity.overflow` | 混合基數計數盤總容量超過 64 位元整數上限。 | Total mixed-radix capacity exceeds 64-bit signed integer limits. |
| `dispenser.start.invalid` | 起始值「`{0}`」無法與設定的計數盤匹配或已超出容量。 | Starting sequence value '`{0}`' cannot be matched against the configured disks or exceeds capacity. |
| `segment.literal.empty` | 常值片段的文字內容不可為空。 | Literal segment text cannot be empty. |
| `segment.date.format_invalid` | 日期片段格式「`{0}`」無效。 | Date segment format '`{0}`' is invalid. |
| `segment.date.hierarchy_incomplete` | 以「`{0}`」為重設期間時，日期片段必須完整包含所有較粗的時間階層。 | Date segments must include all coarser calendar units when resetting by period '`{0}`'. |
| `segment.period.finer_than_date` | 顯式指定的重設期間「`{0}`」不可細於日期片段顯示的時間單位。 | Explicit period '`{0}`' cannot be finer than the calendar units displayed in date segments. |
| `segment.field.source_required` | 欄位片段必須指定值來源名稱。 | Field segment source name is required. |
| `segment.field.source_unknown` | 欄位片段引用了未註冊的值來源「`{0}`」。 | Field segment references unregistered value source '`{0}`'. |
| `segment.disk.symbols_required` | 自訂計數盤至少須設定兩個符號。 | Custom disk segment requires at least two symbols. |
| `segment.disk.symbol_empty` | 自訂計數盤不可包含空符號。 | Custom disk symbols cannot be null or empty. |
| `segment.disk.symbols_duplicate` | 自訂計數盤包含重複符號「`{0}`」。 | Custom disk contains duplicate symbol '`{0}`'. |
| `segment.disk.kind_invalid` | 不支援的計數盤種類「`{0}`」。 | Unsupported disk kind '`{0}`'. |
| `segment.unknown` | 不支援的格式片段類型「`{0}`」。 | Unsupported segment type '`{0}`'. |

## 自訂或擴充語言格式化器

若系統需額外支援日文或自訂文句規範，實作 `ISerialMessageFormatter` 並透過 DI 註冊（需置於 `AddSeqodometer()` 前或使用 `services.Replace`）即可：

```csharp
public sealed class CustomMessageFormatter : ISerialMessageFormatter
{
    public string Format(SerialValidationError error)
    {
        // 依 error.Code 與 error.Arguments 查表翻譯
        return $"{error.Code}: {string.Join(", ", error.Arguments)}";
    }
}
```
