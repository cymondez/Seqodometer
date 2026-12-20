# AGENTS.md — Seqodometer Engineering & Integration Guide

Instructions for AI coding agents consuming or maintaining the `Seqodometer` repository.

## 1. Repository Layout

- Target framework: `.NET 10` (`net10.0`) exclusively (no legacy TFMs).
- `src/Seqodometer.Abstractions/` — Narrow ports (`ISequenceCounterRepository`, `ISerialDefinitionRepository`, `ISerialDefinitionSource`, `IDistributedLock`, `ISerialClock`, `ISerialScopeAccessor`, `ISerialMessageFormatter`, `IContextValueSource`), domain records (`SerialDefinition`, `SerialSegment`, `SerialJson`), and exceptions. **Zero external NuGet dependencies.**
- `src/Seqodometer/` — Pure `.NET 10` BCL odometer engine (`SerialTemplate`, `SequenceTemplate`, `SerialDefinitionValidator`), 4-tier `S -> G -> C -> D` resolver, ref-counted `LocalDistributedLock`, bounded `CachingSerialDefinitionRepository`, bilingual messages (`en` / `zh-Hant`), and container-free `SeqodometerRuntime.Create(...)`. **Only depends on `Seqodometer.Abstractions`.**
- `src/Seqodometer.Extensions.DependencyInjection/` — Composable `AddSeqodometer(...)`, concrete-forwarding `UseClock<T>` / `UseScopeAccessor<T>` / `UseDistributedLock<T>`, `IConfiguration` C-tier parser, and `IServiceScopeFactory`-backed lock validation.
- `src/Seqodometer.EntityFrameworkCore/` — Optional relational `DbContext` bridge (`EfCoreSequenceCounterRepository<TDbContext>`, `EfCoreSerialDefinitionRepository<TDbContext>`, `ConfigureSeqodometer()`). **Does not depend on `Extensions.DependencyInjection`.**
- `tests/` — Three xUnit test suites (`Seqodometer.Tests`, `Seqodometer.Extensions.DependencyInjection.Tests`, `Seqodometer.EntityFrameworkCore.Tests`).
- `sample/Seqodometer.Sample.Mvc/` — Single-application ASP.NET Core MVC demo (`IsPackable = false`).
- `website/` — Docusaurus v3 documentation site (Dawn / Dusk themes) with auto-generated `/llms.txt`, `/llms-full.txt`, and `/llms/*.md` via `website/plugins/llms-txt/index.ts`.
- `VERSION` / `CHANGELOG.md` / `LICENSE` — Single SemVer source of truth (`VERSION`), Keep a Changelog history, and MIT license.
- `scripts/check_release_versions.py` & `.githooks/pre-push` — Release version audit and two-stage immutable-tag pre-push safety guard.
- `.github/workflows/` — `ci.yml` (Ubuntu + Windows `.NET 10`), `docs.yml` (subpath/root build + `llms.txt` validation + GitHub Pages), and `release.yml` (NuGet OIDC Trusted Publishing + GitHub Release + Pages).
- `.agents/skills/release-workflow/SKILL.md` — Two-stage release runbook and post-release version progression skill.

## 2. Hard Invariants (Do Not Break)

1. **Package Boundaries**: Never add third-party packages to `Seqodometer.Abstractions` or `Seqodometer`, and never add a DI package dependency to `Seqodometer.EntityFrameworkCore`. Verified automatically by `PackageBoundaryTests` and `EntityFrameworkCore_Assembly_Should_Not_Expose_Internal_Rows_Or_Depend_On_Di_Package`.
2. **EF Core ChangeTracker Isolation**: `EfCoreSequenceCounterRepository` and `EfCoreSerialDefinitionRepository` must never call shared `DbContext.SaveChangesAsync()` on relational databases. Counter updates use `ExecuteUpdateAsync` with optimistic check, definition updates/deletes use `ExecuteUpdateAsync` / `ExecuteDeleteAsync`, and inserts use parameterized SQL (`EfCoreRelationalSqlHelper.ExecuteInsertAsync`) inside `CurrentTransaction` + Savepoints, catching only provider unique-constraint codes.
3. **Portable Database Indexes**: Use normalized non-null keys (`scope_key`, `period_key`) in standard composite unique indexes instead of provider-specific filtered indexes (`HasFilter`). Always keep `scope = null`, `""`, and `"_"` strictly isolated (`""` vs `"s:"` vs `"s:_"`).
4. **Lock Keys & Eviction**: `DistributedLockGuard` uses injective length-prefixed lock keys; `LocalDistributedLock` evicts and disposes `SemaphoreSlim` entries on final release via reference counting; `UseDistributedLock(..., ServiceLifetime.Scoped)` must continue passing `ValidateScopes` and `ValidateOnBuild`.
5. **Definition Validation**: `SerialDefinition.Name` permits only ASCII `[A-Za-z0-9._-]+` (<= 64 chars); `SerialTemplate.HasAmbiguousDiskEncoding` rejects multi-char custom disk sets with ambiguous concatenations (`dispenser.disks.ambiguous`).
6. **Composable DI & Safe Config**: Repeated `AddSeqodometer(...)` calls must compose sequences, value sources, and code defaults without resetting `ConfigurationSectionPath`; `ConfigurationSerialDefinitionSource` parses `"true"`/`"false"` as booleans only for `inKey` and rejects gapped numeric array indices.
7. **Analyzers**: `<TreatWarningsAsErrors>true</TreatWarningsAsErrors>` and XML documentation `<GenerateDocumentationFile>true</GenerateDocumentationFile>` apply to all `src/` projects.
8. **Two-Stage Release & Immutable NuGet Tags**: Follow `.agents/skills/release-workflow/SKILL.md`. Never bypass `.githooks/pre-push` (`--no-verify`), never push `main` and a `v*` tag together, never delete or move a pushed release tag, and keep `VERSION` as the single version source verified by `python scripts/check_release_versions.py --audit`.

## 3. Common Commands

```powershell
# .NET build, test, and pack
dotnet restore Seqodometer.sln
dotnet build Seqodometer.sln -c Release --no-restore
dotnet test Seqodometer.sln -c Release --no-build
dotnet pack Seqodometer.sln -c Release --no-build -o ./artifacts

# Run ASP.NET Core MVC sample
dotnet run --project sample/Seqodometer.Sample.Mvc

# Docusaurus docs (regenerates llms.txt & llms-full.txt on build/start)
pnpm --dir website install
pnpm --dir website typecheck
pnpm --dir website build
pnpm --dir website start
```

## 4. Machine-Readable Docs

- `website/build/llms.txt` (served at `/llms.txt`)
- `website/build/llms-full.txt` (served at `/llms-full.txt`)
- `website/build/llms/**/*.md` (served at `/llms/<docId>.md`)
