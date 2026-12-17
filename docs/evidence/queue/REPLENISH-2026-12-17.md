# Rolling Work Queue replenishment inventory (2026-12-17)

Author: Cloud analysis agent (read-only on source). Integration head at analysis: `3d65f6bfa` (`origin/feature/batch-1-2-cloud`). Method: git grep on Hasm.Api/Hasm.Admin/frontend, STATUS records on `origin/local/q-l*`, hygiene HYG2/HYG4 lists. Published progressively: each area is appended once verified. Nothing here is an owner decision.

Stale-inventory finding: `docs/UNWIRED-INVENTORY-2026-12-13.md` is stale for: stock valuation (`StockValuationEndpoints.cs`), tax/ledger reports (`OperationalReportEndpoints.cs`), clearing balance (`InterBranch/Api/ClearingBalanceReadService.cs`), migration template download (`MigrationTemplateEndpoints.cs`), bank statement import (`POST /accounts/{id}/statements`, parsers used by `StatementImportPipeline.cs`), print templates (`PrintTemplateEndpoints.cs`), reservations/sales/recurring endpoints. Do not allocate those.

## READY

### Q-L10 Offline-draft sync engine and Tauri adapter port (Phase 4.7 S3/S4 remainder, non-visual)
- Objective: shared TS client that drains the DraftStore queue against the offline-drafts server contract: typed transport (eligible-types, idempotent put, validate-draft dry-run), reconnect detector (injected), retry with bounded backoff and parking, conflict/needs_review mapping using the existing `syncMachine`, user-switch wipe hook, and a `TauriDraftStore` that implements the `DraftStore` interface through an injected `invoke` port (no Tauri import, no command registration). Fake-transport unit tests.
- Boundaries (NEW only): `src/frontend/apps/web/src/desktop/drafts/{syncEngine,draftTransport,reconnect,tauriDraftStore}.ts` + `*.test.ts`; evidence `docs/evidence/queue/Q-L10-STATUS.md`. Allowed existing edit: `drafts/index.ts` re-export lines only.
- Exclusions: `lib.rs`, Cargo, any Rust command or OS key provider (Sealer) work, UI/strings/screens, `packages/api-client/src/index.ts` (Cloud re-export line via CLOUD-REQUESTS), `Program.cs`/mapping of `OfflineDraftsEndpoints`, migrations, permission codes.
- Reservations: none beyond own new files; Q-L5 files (`fakeDraftStore.ts`, `syncMachine.ts`, `types.ts`) read-only (change = Cloud request).
- Dependencies / decisions: Q-L5 DELIVERED (`local/q-l5-offline-drafts` @ 6900fdb5): start from integration head and merge that branch (files not yet on the head). Q-DSK-001 approved. Server routes inert/UNMAPPED (`LocalWork/OfflineDraftsEndpoints.cs`): tests use fake transport only. No owner decision, migration or permission code needed.
- Start source: `3d65f6bfa` + merge `origin/local/q-l5-offline-drafts`.
- Acceptance: contract `docs/api-contracts/offline-drafts.md` mapping table (every status/refusal code to a state), idempotent replay never double-submits, parked items never auto-retried, wipe on user switch, tests deterministic (fake timers), `npm run typecheck` and vitest for the folder pass; counts recorded.
- Effort: 16-28 h.
- Duplicate check: `git grep -i "offline-drafts\|validate-draft" -- src/frontend/packages` finds nothing; server S5 invariants already exist (`tests/integration/Hasm.Database.IntegrationTests/OfflineDraftDatabaseTests.cs`: dry-run no rows, no ledger/stock/counter row, replay, needs_review, isolation) so NO new PG tests; Q-L5 STATUS covers only store + state machine; no `desktop/drafts` sync/transport on head or other Local branches.
- Parallel: yes (frontend-only new folder).
