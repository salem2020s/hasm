# LB test prerequisites (Cloud, 2026-12-15)

Source-level, derived from the repository on `origin/feature/batch-1-2-cloud`; nothing here was executed on the owner machine. Related: `docs/LOCAL-PG-RUNNER-DESIGN.md`, `docs/LOCAL-SDK-INSTALL.md`, `LB-LAUNCH-ASSIGNMENT-2026-12-15.md`.

## Toolchain
- .NET SDK 10.0.x (`.github/workflows/backend.yml` `dotnet-version: 10.0.x`; projects target `net10.0`). There is no `global.json`; the installed SDK must be 10.0.x.
- Solution: `src/backend/Hasm.slnx`. Test projects: `tests/unit/Hasm.Infrastructure.Tests`, `tests/integration/Hasm.Api.Tests`, `tests/integration/Hasm.Database.IntegrationTests`.
- Node 24 (`frontend.yml`) is needed only for `node scripts/ops/hasm-query.js`, `node tools/verify/check-docs.js` and the `local-pg-gate.js` helper. No frontend build is needed for LB.
- PostgreSQL 16 binaries at `/usr/lib/postgresql/16/bin` (override `HASM_PG_BIN`) for the owner WSL machine.

## NuGet prefetch (owner action)
`local-pg-test.sh` builds with `dotnet build src/backend/Hasm.slnx -c Release --no-restore` and never restores (no network). Packages must already be restored for the launch base: the owner runs the `prefetch` step once per pinned base (`local-sdk-ctl.js prefetch --base-sha <sha> ...`, `docs/LOCAL-SDK-INSTALL.md`; the repository has no `packages.lock.json`, so it is trust-on-first-use). Without it the wrapper exits `BUILD REFUSED`; Local then records the blocker once, runs unit tests where a restored cache exists and continues with non-PostgreSQL slices. Local must not obtain packages itself.

## PostgreSQL and resources
- Only `scripts/test-pg/local-pg-test.sh`: unprivileged (refuses root), disposable cluster on 127.0.0.1:5433, never 5432, own-run cleanup. Syntax: `--list`, `--class <Class>` (repeatable), `--expect <Class>=<N>` for a NEW class not yet in the registry, `--workers 1|2|3|auto` (default 2, max 3), `--no-build`, `--keep-results <new abs dir>`. Exit 0 pass, 1 fail, 2 refusal, 3 resources too low.
- Refuses to start below 4096 MiB available RAM; active tests are never terminated; one heavy build at a time. Machine limits come from the owner's `hasm_resource_policy.json`.
- On the Cloud VM none of this applies: only Cloud runs `scripts/test-pg/cloud-validate.sh`.

## Test classes per phase
Run `scripts/test-pg/local-pg-test.sh --list` first; class names and registry counts come from it.
- LB-1 existing PostgreSQL classes: `UpdateDatabaseOpsTests`, `UpdateLiveFactsReaderTests`, `UpdateLivePreflightReaderTests` (in `Hasm.Database.IntegrationTests`). Unit tests (no PostgreSQL): `UpdateApplyEngineTests`, `UpdateDatabaseStepsTests`, `UpdateAdminCliTests`, `UpdateLivePreflightChecksTests`, `UpdateJournalPreflightTests`, `UpdatePackageVerifierTests` in `Hasm.Infrastructure.Tests`: `dotnet test tests/unit/Hasm.Infrastructure.Tests --no-restore --filter "FullyQualifiedName~Update"` (unit project only; never a PostgreSQL project).
- LB-2: existing `BankReconciliationEndpointTests` and the isolation class (find it with `--list`) must stay green; new `StatementSource*` classes run with `--expect`. Unit: `StatementImportAdapterTests`, `StatementUnitTests`, `BankReconciliationApiTests`.
- LB-3: new `OfflineDraft*` classes with `--expect`; API-host tests in `Hasm.Api.Tests` (in-memory host, no PostgreSQL unless the class is in the Database project).
- A newly authored PostgreSQL class needs `--expect <Class>=<N>` with N counted from source; the gate requires executed equals expected and skipped zero for PostgreSQL facts. Cloud adds the registry line; Local never edits `backend.yml`.

## Evidence format
Per slice in `docs/evidence/lb-<n>/PROGRESS.md`: command, class, expected N, executed N, skipped, failures by name, head SHA, label LOCAL EVIDENCE. Unit tests: filter and counts from the console summary. Skipped must be zero everywhere: the CI guard rejects `Skip =`, `[Ignore]`, `[Explicit]`, `Assert.Skip`, `[SkippableFact]` and conditional skips, so Local writes none. Items waiting for a Cloud wiring step are listed in a separate PENDING-CLOUD section of `PROGRESS.md` and never counted as passed.

## NOT VERIFIED
Windows-native behaviour (PowerShell adapters, named mutex, ACLs, installer, signed packages, certificate), the real NuGet restore hosts, the real Claude Agent SDK containment, real PostgreSQL through the owner machine wrapper for these classes, and any hosted-CI outcome. Real signed-package update exercise needs T-WIN-005 / T-UPD-001 and stays NOT VERIFIED.
