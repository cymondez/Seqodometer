# Changelog

All notable changes to **Seqodometer** will be documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [1.0.0] - 2026-12-20

Initial stable release of **Seqodometer** for `.NET 10` (`net10.0`), the modern successor and recommended replacement for [`cymondez/SerialNumber`](https://github.com/cymondez/SerialNumber).

### Added

- **`Seqodometer.Abstractions`**: Zero-dependency narrow behavioral ports (`ISequenceCounterRepository`, `ISerialDefinitionRepository`, `ISerialDefinitionSource`, `IDistributedLock`, `ISerialClock`, `ISerialScopeAccessor`, `ISerialMessageFormatter`, `IContextValueSource`), domain models (`SerialDefinition`, `SerialSegment`, `SerialJson`), and structured validation/runtime exceptions.
- **`Seqodometer`**: Pure `.NET 10` BCL stateless mixed-radix odometer engine (`SerialTemplate`, `SequenceTemplate`, `SerialDefinitionValidator`), DFS starting-value parsing, exact BFS multi-char custom disk ambiguity rejection (`dispenser.disks.ambiguous`), ASCII `[A-Za-z0-9._-]+` dispenser name validation, 4-tier `S -> G -> C -> D` whole-tree resolver, ref-counted `LocalDistributedLock` with idle eviction, injective length-prefixed lock keys (`DistributedLockGuard`), bounded `CachingSerialDefinitionRepository` (TTL sweep + negative-cache-first eviction), bilingual messages (`en` / `zh-Hant`), and container-free `SeqodometerRuntime.Create(...)`.
- **`Seqodometer.Extensions.DependencyInjection`**: Composable repeated `AddSeqodometer(...)` registration, concrete-type forwarding and factory/instance overloads for `UseClock`, `UseScopeAccessor`, and `UseDistributedLock`, `IServiceScopeFactory`-backed lock validation compatible with `Scoped` distributed locks, and type-safe `IConfiguration` C-tier parsing (preserving literal `"true"`/`"false"` strings and rejecting gapped array indices).
- **`Seqodometer.EntityFrameworkCore`**: Optional relational `DbContext` bridge (`EfCoreSequenceCounterRepository<TDbContext>`, `EfCoreSerialDefinitionRepository<TDbContext>`, `ConfigureSeqodometer()`) with `ChangeTracker` isolation (no shared `DbContext.SaveChangesAsync()` on relational providers), portable non-filtered composite unique indexes (`scope_key`, `period_key`), Savepoint-guarded parameterized inserts, narrow unique-constraint retry codes, and outer transaction rollback reclamation.
- **ASP.NET Core MVC Sample & Documentation**: Added `sample/Seqodometer.Sample.Mvc` (`IsPackable = false`) demonstrating 4-step dispenser configuration and transactional work-order numbering, plus a Docusaurus v3 site under `website/` with Dawn/Dusk themes and auto-generated `/llms.txt`, `/llms-full.txt`, and `/llms/*.md` mirrors.
- **Release Governance & Automation**: Added root `VERSION` single source of truth, `LICENSE` (MIT), `.gitattributes`, `scripts/check_release_versions.py`, `.githooks/pre-push`, GitHub Actions two-stage workflows (`ci.yml`, `docs.yml`, `release.yml` with NuGet OIDC Trusted Publishing), and `.agents/skills/release-workflow/SKILL.md`.

See the [release notes](docs/release-notes/1.0.0.md) for package installation and highlights.
