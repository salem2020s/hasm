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

### Q-L11 Typed non-visual adapters for mapped write/operate routes (Part-B S-1 revived; speculative value until screens are cleared, rank 3)
- Objective: typed TS adapters with fake-transport tests for routes already mapped and used by held screens: bank reconciliation session (open, import statement via existing `uploadTransport`, match, void, review, flags), print template management (check/publish/retire), reservations, recurring runs, sales documents, with gated-501 and refusal-code handling via existing `lw/errors.ts`.
- Boundaries (NEW only): `src/frontend/packages/api-client/src/lw/ops/*.ts` + tests; evidence `docs/evidence/queue/Q-L11-STATUS.md`. Exclusions: `api-client/src/index.ts` and `lw/index.ts` re-export (Cloud request), screens, `messages.*`, `screenRegistry`, Codex shell files, any backend file, permission codes.
- Reservations: none (new folder). Sequence AFTER Q-C2 re-export of `lw` is in place (already integrated, f75d44858); drop any file Cloud has since added under `lw/`.
- Dependencies / decisions: none; no owner decision, migration or permission code.
- Start source: `3d65f6bfa`.
- Acceptance: one adapter per route family, path building only through `buildLwPath`/new route ids in the new folder (no edit of `routes.ts`), tests for success, 4xx refusal code, 501 gate, abort; typecheck and vitest pass with counts recorded.
- Effort: 14-24 h.
- Duplicate check: `git grep -il "bankSession\|void-match\|/matches/" -- src/frontend/packages src/frontend/apps` returns nothing; `lw/` holds only routes/report/upload transport/errors (read-only report layer); routes verified mapped: `Hasm.Api/Company/BankReconciliationEndpoints.cs` lines 26-36, `PrintTemplateEndpoints.cs`, `ReservationEndpoints.cs`, `RecurringEndpoints.cs`, `SalesDocumentEndpoints.cs`.
- Parallel: yes with Q-L10 (different folders).

### Q-L12 Administrator and operations documentation, bilingual, for what is implemented (RELEASE1-ACCEPTANCE section J, T-QA-007 carve-out)
- Objective: end-to-end English and Arabic guides written from the SOURCE of implemented commands/behaviour: backup/restore and recovery drills, audit export/verify/retention, identity and approval administration commands, update verify/preflight (apply stays "not wired"), Linux install (using Q-L3 evidence and `docs/runbooks/linux`), troubleshooting from error-code catalogue. Every step cites the source command or file; unverified platform behaviour (Windows installer, licensing activation) is stated NOT VERIFIED, never described as working; no human sign-off claimed.
- Boundaries (NEW only): `docs/admin-guide/{backup-restore,audit-and-retention,identity-and-approvals,updates,linux-operations,troubleshooting}.md` and `*.ar.md`; `docs/user-guide/` only the existing DRAFT-V3 files may be edited. Existing `README.md`/`cli-reference.md` read-only except link lines. Exclusions: `docs/RELEASE1-*`, ROADMAP, protected docs, any source or test file.
- Dependencies / decisions: none for the carve-out; installer/licensing chapters wait for Q-C5/Q-C9 validation and D-569 (excluded here). Language QA per `docs/VISUAL-LOCALIZATION-QA.md` glossary; independent bilingual editorial review is Cloud's.
- Start source: `3d65f6bfa`.
- Acceptance: every command in the guides exists in `Hasm.Admin/Program.cs` usage text (a checklist table maps guide step to source line), AR/EN parity table, no claim beyond source.
- Effort: 20-32 h.
- Duplicate check: `ls docs/admin-guide` = `README.md`, `cli-reference.md` only; `ls docs/user-guide` = two DRAFT-V3 operations files; no Windows/backup guide in any `local/*` or hygiene candidate list (HYG2/HYG4 contain none).
- Parallel: yes (docs only).

## Ranking and parallelism
1. Q-L10 (product code, 16-28 h) 2. Q-L12 (20-32 h) 3. Q-L11 (14-24 h). All three are file-disjoint and can run in parallel with Q-L1..Q-L7 follow-ups. Verified READY count: 3 (not 8-12): the remaining Local-capable scope is almost entirely gated, see below. Total about 50-84 h.

## BLOCKED (do not start; exact blocker)
| Area | Blocker |
|---|---|
| Q-L8 installer OS ports | `Installer/Execution/*` and `UninstallExecutor.cs` exist ONLY on `claude/lw-m12-installer` (split out by 4647d46f8, absent from head); branch @ 2521a5fe9 carries the owner-gated `PlanExecutionDisabledTests` exemption patch (protected); needs Q-C5 merge and the owner's exemption authorization |
| Q-L9 / T-UI-004/005 screens, Screen B, allocation host, designers, purchasing/sales, FX/cheque screens | Q-C7 design clearance; Codex-owned shell files |
| Persistence-backed services already written but unwired: reservation resolution (`SqlReservationResolutionStore`, company 0079), recurring templates (`SqlRecurringTemplateStore`, 0080), report designer (`SqlReportDesignStore`, 0078), FX sources (`SqlFxRateSourceStore`, 0082), supplier clearing (`SqlSupplierInvoiceClearingWriter`, 0076), migration stage (0085/0086), cheque 0083/0084, bank-rec close 0074 | migrations unauthorized (Q-C4, exact-hash owner authorization); `git grep` shows each class declared once with no caller |
| Print preview endpoint (`PrintPreviewService`), ageing/cheque/aggregation report-catalogue families | contract and permission-code decisions (Cloud/lead, PermissionCatalog protected) |
| Tauri DPAPI Sealer, `draft_store` command registration, Rust dependency set | Cloud request (Cargo, `lib.rs`), gdk/cargo not available; Q-L4 validation |
| Licensing gates (`CountedActionGate`, `LicenceEnforcement`) | D-569 blocker |

## Cloud/Opus only (accounting, security, wiring; Local must not take)
3.8D compensation/cost-replay chain (`Costing/Compensation*`, D-214), GRNI and landed-cost wiring (`MasterGrniReadService`, `MasterLandedCostApplication`, N-22), FX revaluation/realized planner (`Fx*`, Q-FX), cash/cheque posting (D-214), credit-limit and credit-note wiring (`CreditLimitEvaluator` has only `ReceivableCreditLimitCheck` caller; approval seam), cost-of-sales slice D (`CostOfSalesDerivation` InvalidLedgerData from LW-V3), `DrTokenVerifier`/`SecurityNoticeService` (security, exact GRANT D-597), emergency account (T-IDN-002), data-migration apply and analysis wiring, `Master2*` adapter registrations (Cloud wiring). Hygiene recoveries (`claude/cloud-ops-1-e`, `lbm-n6-guards`, `cloud-warn-triage`, `v20-fix2`, `mig-guard-harden`, `feature/pg-template-db` seams in `CompanyProvisioner`, `mobile-web-slice-4` in `packages/ui`) are Cloud/Codex owned.

## Not verified here
No build or test was run; all existence claims are `git grep`/`git ls-tree` on `3d65f6bfa`. Class-reference counts come from a name-occurrence scan of `src/` (Infrastructure, Api, Admin) and can miss reflection or generic-registration use. Offered items assume Q-L1..Q-L7 stay with their owners.
