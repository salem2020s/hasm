# LW-M13 launch (generic Broker launcher template; NOT launched)

Status: prepared. LW-M13 must NOT be launched until the owner confirms that the Broker (P0-3) is operational (`docs/LOCAL-WORKER-P0-BROKER.md` section 5 and the section 4 verification rows D0 to D6 passed). Nothing here starts a worker. This file is Cloud-authored launch documentation, not an authorization of anything beyond the pinned brief.

## Values that stay placeholders until the Broker PR and the brief docs are merged
| Placeholder | Meaning | How Cloud fills it |
|---|---|---|
| `<BROKER_SHA>` | commit of the reviewed Broker scripts (the owner's `C:\HASM\broker-wt` must be at it; copy `Setup-HasmWorker.template.ps1` to `C:\HASM\Setup-HasmWorker.ps1` again whenever it changes) | broker merge commit on `main` |
| `<BASE_SHA>` | Cloud base commit the worker starts from (40 hex, on `origin/main`) | `origin/main` at launch time |
| `<BRIEF_REF>` | a commit reachable in the owner's clone that contains the brief with the hash below (after the docs PR merges: its merge commit) | docs PR merge commit |

Everything else is concrete and pinned: package `LW-M13`, brief `docs/local-worker/ASSIGNMENT-LW-M13.md`, brief SHA-256 (the launcher hashes `git show <BRIEF_REF>:<BriefPath>` and refuses a mismatch), the allow-list and the phases text. No `-Executable` entries (this package creates no executable files). If the brief changes, the hash and this file change together (`scripts/ops/tests/lw-m13-launch.test.js` enforces it).

## Allow-list (broker form: exact files and `dir/*` only)
- Six endpoint files (new, exact names) in `src/backend/Hasm.Api/Company/`: CommercialReconciliation, MigrationTemplate, InterBranch, PurchaseDocument, PurchaseAccounting, SalesDocument `...Endpoints.cs`.
- `src/backend/Hasm.Infrastructure/InterBranch/Api/*` (dedicated new directory).
- `tests/unit/Hasm.Infrastructure.Tests/Lw13/*` and `tests/integration/Hasm.Database.IntegrationTests/Lw13/*` (dedicated new directories; the old mid-name wildcards `Foo*.cs` are not accepted by the broker and were replaced by these; the brief says so).
- Six contract documents (exact) in `docs/api-contracts/` and `docs/evidence/lw-m13/*`.
- Not in the list (Cloud-owned, requested by the worker through `docs/evidence/lw-m13/WIRING-REQUEST.md` and `ENDPOINT-MATRIX-REQUEST.md`): `Program.cs`, `PermissionCatalog.cs`, the matrix test files, the backend.yml registry, `errorCodes.test.ts`, every protected path and migration.

## Pre-launch checks
1. The owner confirmed the Broker operational (rows D0 to D6 passed, `BROKER VALIDATION PASS`, push enabled with the recorded authorization).
2. No Local console is running (the launcher refuses a non-idle worker).
3. `C:\HASM\broker-wt` is at `<BROKER_SHA>`, clean, pins verified, and `C:\HASM\Setup-HasmWorker.ps1` is a fresh copy of the template.
4. The reservation is created by the launcher itself from the parameters below (no separate reserve command); a relaunch renews only an IDENTICAL reservation.

## Command (PowerShell 5.1, ONE line; step 1 = setup)
```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File C:\HASM\Setup-HasmWorker.ps1 -Package LW-M13 -BriefRef <BRIEF_REF> -BriefPath docs/local-worker/ASSIGNMENT-LW-M13.md -BriefSha256 05b7c1497167a2162d7c4b20b5905c0cc026636cfada43601532de04178043d4 -BaseSha <BASE_SHA> -Allowed 'src/backend/Hasm.Api/Company/CommercialReconciliationEndpoints.cs','src/backend/Hasm.Api/Company/MigrationTemplateEndpoints.cs','src/backend/Hasm.Api/Company/InterBranchEndpoints.cs','src/backend/Hasm.Api/Company/PurchaseDocumentEndpoints.cs','src/backend/Hasm.Api/Company/PurchaseAccountingEndpoints.cs','src/backend/Hasm.Api/Company/SalesDocumentEndpoints.cs','src/backend/Hasm.Infrastructure/InterBranch/Api/*','tests/unit/Hasm.Infrastructure.Tests/Lw13/*','tests/integration/Hasm.Database.IntegrationTests/Lw13/*','docs/api-contracts/commercial-reconciliation.md','docs/api-contracts/data-migration-templates.md','docs/api-contracts/inter-branch-clearing-balance.md','docs/api-contracts/purchase-documents.md','docs/api-contracts/purchase-accounting.md','docs/api-contracts/sales-documents.md','docs/evidence/lw-m13/*' -Phases '(M-A 3.13 reconciliation report, M-B 3.27 M3 template download, M-C 3.22 clearing report, M-D 3.15 purchase documents, M-E 3.15 purchase accounting mapping, M-F 3.16 sales header, M-G consolidation; milestone by milestone, in this order)' -BrokerSha <BROKER_SHA>
```

## Step 2 = launch (the same line plus `-Launch`)
```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File C:\HASM\Setup-HasmWorker.ps1 -Package LW-M13 -BriefRef <BRIEF_REF> -BriefPath docs/local-worker/ASSIGNMENT-LW-M13.md -BriefSha256 05b7c1497167a2162d7c4b20b5905c0cc026636cfada43601532de04178043d4 -BaseSha <BASE_SHA> -Allowed 'src/backend/Hasm.Api/Company/CommercialReconciliationEndpoints.cs','src/backend/Hasm.Api/Company/MigrationTemplateEndpoints.cs','src/backend/Hasm.Api/Company/InterBranchEndpoints.cs','src/backend/Hasm.Api/Company/PurchaseDocumentEndpoints.cs','src/backend/Hasm.Api/Company/PurchaseAccountingEndpoints.cs','src/backend/Hasm.Api/Company/SalesDocumentEndpoints.cs','src/backend/Hasm.Infrastructure/InterBranch/Api/*','tests/unit/Hasm.Infrastructure.Tests/Lw13/*','tests/integration/Hasm.Database.IntegrationTests/Lw13/*','docs/api-contracts/commercial-reconciliation.md','docs/api-contracts/data-migration-templates.md','docs/api-contracts/inter-branch-clearing-balance.md','docs/api-contracts/purchase-documents.md','docs/api-contracts/purchase-accounting.md','docs/api-contracts/sales-documents.md','docs/evidence/lw-m13/*' -Phases '(M-A 3.13 reconciliation report, M-B 3.27 M3 template download, M-C 3.22 clearing report, M-D 3.15 purchase documents, M-E 3.15 purchase accounting mapping, M-F 3.16 sales header, M-G consolidation; milestone by milestone, in this order)' -BrokerSha <BROKER_SHA> -Launch
```

NOT VERIFIED: execution on Windows/PowerShell 5.1 (no PowerShell on the authoring machine); only the allow-list acceptance by `broker-reserve.js` and the brief hash are tested on Linux.
