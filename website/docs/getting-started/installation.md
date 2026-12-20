---
title: 安裝套件
sidebar_position: 1
---

import Tabs from '@theme/Tabs';
import TabItem from '@theme/TabItem';

Seqodometer 全面面向 **`.NET 10`（`net10.0`）**，各套件採用清晰的漸進式相依結構，請依照執行環境選擇所需套件：

## 套件選用矩陣

| 應用場景 | 建議安裝套件 | 說明 |
| :--- | :--- | :--- |
| 建立共用的領域介面層或自訂儲存套件 | `Seqodometer.Abstractions` | 僅含介面契約、模型與 `SerialJson` |
| 純 C# 函式庫、Console、背景 Worker（無 MSDI 容器） | `Seqodometer` | 內含 `SeqodometerRuntime.Create(...)` 與記憶體預設實作 |
| ASP.NET Core / Generic Host DI 應用 | `Seqodometer.Extensions.DependencyInjection` | 自動引入 `Seqodometer` 與 `Abstractions` |
| 使用 EF Core 關聯式資料庫持久化與交易協調 | `Seqodometer.EntityFrameworkCore` | 可同時配合 DI 或純 C# 使用 |

## 安裝指令

<Tabs>
  <TabItem value="aspnetcore" label="ASP.NET Core + EF Core（最常見）" default>

```bash
dotnet add package Seqodometer.Extensions.DependencyInjection
dotnet add package Seqodometer.EntityFrameworkCore
```

  </TabItem>
  <TabItem value="pure-core" label="純 C#（零容器 / 零 ORM）">

```bash
dotnet add package Seqodometer
```

  </TabItem>
  <TabItem value="abstractions" label="僅引用介面契約">

```bash
dotnet add package Seqodometer.Abstractions
```

  </TabItem>
</Tabs>

:::tip 本機套件封裝與原始碼參考
若直接從原始碼建置本倉庫（需 `.NET 10 SDK`），可使用以下指令打包全部四個正式 `.nupkg` 套件至 `artifacts/`：

```powershell
dotnet pack Seqodometer.sln -c Release -o ./artifacts
```
:::
