---
name: release-workflow
description: >-
  Seqodometer two-stage release workflow, single-source VERSION governance,
  NuGet.org OIDC Trusted Publishing, pre-release audit, hotfix exceptions, and
  post-release version progression (<next>-dev). Use when preparing a release,
  cutting vX.Y.Z tags, advancing VERSION after a release, handling a main
  hotfix, or verifying release readiness.
---

# Seqodometer 兩階段發版與版本推進流程

本 Skill 定義 Seqodometer 正式版發布（`vX.Y.Z`）、預發佈（`vX.Y.Z-rc.N`）、發版後版本號推進、Hotfix 例外與發版驗證 Gate 的標準流程。

## 版本號策略與不可變原則

- **單一版本來源**：根目錄 `VERSION`（必須維持 LF 換行，受 `.gitattributes` 保護）；`Directory.Build.props`、`website/docusaurus.config.ts` 與 `website/plugins/llms-txt/index.ts` 皆直接讀取 `VERSION`，`website/package.json` 的 `version` 須與 `VERSION` 一致。
- **Major / Minor 正式版（`vX.Y.0`）**：交付完整版本能力；`v1.0.0` 起遵守 SemVer 2.0 公開 API 與資料表結構相容承諾。
- **Pre-release（`vX.Y.Z-rc.N`）**：可用於首次驗證 NuGet Trusted Publishing 與實際消費端安裝流程，GitHub Release 會自動標記為 `--prerelease`。
- **Patch / Hotfix（`vX.Y.Z`）**：只用於 `main` 分支上的 Bug 修正與安全修補，不混入新功能。
- **NuGet.org 不可變原則**：已推送至 NuGet.org 的版號**無法刪除覆蓋**（只能 Unlist），必須以新 Patch 版修正。
- **正式版發布後版本推進紀律（Post-Release）**：
  1. 正式版（`vX.Y.0`）發布完成、準備進入下一版開發時，**先向維護者確認下一個預計版號**（例如 `1.1.0-dev`）。
  2. 將 `VERSION` 與 `website/package.json` 推進至 `<next>-dev`（commit：`chore(version): advance develop to <next>-dev`）。
  3. **`main` 分支上的 hotfix（`vX.Y.Z`）不套用 `-dev` 推進規則。**

---

## 一、全倉庫反向掃描與自動檢核（禁止只靠正向清單）

切版或升版時，先更新根目錄 `VERSION` 與 `website/package.json`，再執行反向掃描找出所有殘留舊版號或 `-dev` 字串：

```powershell
# 1. Fail-closed 版本一致性檢核 + 全倉庫追蹤檔反向掃描
python scripts/check_release_versions.py --audit

# 2. 補充檢查前一個版號或待切出的 -dev 字串
git -c core.quotepath=false grep -n "<target>-dev"
```

- 除明確的歷史封存檔案（`CHANGELOG.md`、`docs/release-notes/`、`website/pnpm-lock.yaml`、`scripts/`、`.agents/`）外，每一筆命中皆須判定為合法說明或更新為新版號。
- **正式版發布必備文件**：`CHANGELOG.md` 的 `## [X.Y.Z]` 條目與 `docs/release-notes/X.Y.Z.md`。

---

## 二、發版前實質成品審閱（禁止以腳本 PASS 代替判斷）

自動化腳本只是防止已知錯誤重演的最低底線。**在合併 `main`、推送或打 tag 前，必須親自審閱實際產出物：**

1. **套件成品檢核（`.nupkg` / `.snupkg`）**：
   - 確認 `dotnet pack Seqodometer.sln -c Release --no-build -o ./artifacts` 產出**嚴格 4 個 `.nupkg` 與 4 個 `.snupkg`**，檔名版號與 `VERSION` 完全一致，且不包含 `Seqodometer.Sample.Mvc`。
2. **Docusaurus 子路徑與 AI 文件成品檢核**：
   - 以 `DOCS_URL=https://cymondez.github.io`、`DOCS_BASE_URL=/Seqodometer/` 與 `DOCS_BASE_URL=/` 雙重驗證建置。
   - 實際檢視生成的 `website/build/llms.txt`、`website/build/llms-full.txt` 與 `website/build/llms/*.md`（共 14 篇），確認版號正確、連結前綴正確（子路徑含 `/Seqodometer/llms/`）、無殘留 `<Tabs>`/`<TabItem>`/`import` JSX。
3. **入口文件一致性**：
   - 確認 `README.md`、`CHANGELOG.md`、`docs/release-notes/X.Y.Z.md` 與本次實際功能邊界一致。

---

## 三、本機快速驗證與 Pre-Push 安全鎖

```powershell
# 啟用本機 pre-push 防呆鎖（每個 clone 執行一次）
git config core.hooksPath .githooks

# 本機 Gate 驗證
python scripts/check_release_versions.py --audit
dotnet build Seqodometer.sln -c Release --no-restore
dotnet test Seqodometer.sln -c Release --no-build --logger "console;verbosity=normal"
dotnet pack Seqodometer.sln -c Release --no-build -o ./artifacts
pnpm --dir website typecheck
pnpm --dir website build
```

- `.githooks/pre-push` 會強制阻擋：刪除／移動既有遠端 `v*` tag、同一次 push 同時推 `main` 與 release tag、單次推送超過 3 個 tag、或推送尚未存在於 `origin/main` 的 release tag。
- **禁止使用 `--no-verify` 繞過 `.githooks/pre-push`。**

---

## 四、兩階段發版 Git 流程（嚴格遵循）

1. **`develop` 切版準備 commit**：
   - 固定格式：`release(vX.Y.Z): prepare vX.Y.Z release metadata, workflows, skill, changelog, and docs`（後續版本依實際內容微調）。
2. **合併 `develop` 至 `main`（一律使用 `--no-ff`）**：
   ```powershell
   git checkout main
   git merge --no-ff develop -m "release vX.Y.Z"
   ```
   - `main` 的 first-parent 歷史保持整齊的 `release vX.Y.Z` 合併節點，**嚴禁 `--ff-only`**，也**嚴禁在 `main` 直接追加零碎修補 commit**。
3. **Stage 1 — 推送分支並等待遠端 CI / Docs 全部綠燈（不推任何 Tag）**：
   - 經維護者明確確認後執行：`git push origin main develop`
   - 等待 GitHub Actions `.github/workflows/ci.yml`（Ubuntu + Windows `.NET 10` 建置／測試／打包）與 `.github/workflows/docs.yml`（`typecheck` + 子路徑／根路徑建置 + `llms.txt` 檢查）**全部綠燈**。
   - 若遠端 CI 失敗，先閱讀 log 並回 `develop` 修正，絕不提前打 tag。
4. **Stage 2 — 建立 Annotated Tag 並單獨推送觸發發佈**：
   - 確認 `origin/main` 已包含目標 commit，並經維護者確認後：
     ```powershell
     git tag -a vX.Y.Z -m "Seqodometer vX.Y.Z"
     python scripts/check_release_versions.py --verify-tags vX.Y.Z --remote origin
     git push origin vX.Y.Z
     ```
   - 推送單一 `vX.Y.Z` tag 會觸發 `.github/workflows/release.yml`：
     - 驗證 tag 位於 `origin/main` 且與 `VERSION` 一致
     - 執行 Release 建置、測試、打包（4 `.nupkg` + 4 `.snupkg` + `SHA256SUMS.txt`）
     - 透過 **NuGet.org OIDC Trusted Publishing**（`NuGet/login@v1`，Owner `cymondez19870222`，無長期 API Key Secret，無 GitHub Environment）發佈至 `https://api.nuget.org/v3/index.json`（含 `--skip-duplicate`）
     - 以 `docs/release-notes/X.Y.Z.md` 建立 GitHub Release 並附上封裝產物與雜湊檔
     - 建置並部署 Docusaurus 文件站至 GitHub Pages（`github-pages` environment）
5. **發版後同步與保護原則**：
   - 將 `develop` fast-forward 至 `main`：`git checkout develop && git merge --ff-only main`
   - 未經維護者明確指示，**禁止執行 `git push`、`git push --force`、建立／刪除遠端倉庫、或刪除／移動遠端 tag**。
   - **首次發佈提醒**：NuGet.org Trusted Publishing Policy `seqodometer-github-actions` 須於建立後 7 天內完成首次使用以永久啟用。
