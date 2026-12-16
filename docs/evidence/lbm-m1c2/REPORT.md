# REPORT: Cloud dependencies of LB-MASTER-01 Phase A (branch claude/lbm-m1-cloud-2)

Base: origin/local/lb-next 065c7c27, then MERGED origin/local/lb-next @ 3a741ace16b43c2379a0a21c892f80d4eb7ac16d (R-N1..R-N5, B3) into this branch (merge commit 01a94a9fa, no conflicts). All patches below `git apply --check` clean against the merged head. No PR, no migration, no protected file (.github, tools, Migrations, PermissionCatalog, policy JSON) touched.

## Interface notes from Local's review fixes (recorded, adapters conform)
* N1 (unknown tax is default-deny; only `EstablishedTaxFacts`/an explicit `IClearingTaxFactsStatus { ExpectedTaxKnown: true }` is known): Cloud wrote NO clearing-tax adapter; any future one must implement the positive assertion and answer unknown, never zero, for NULL/unreadable sealed tax.
* N2/B3 (all matching lot facts considered; duplicates refused): `SqlSalesTrackingFactsReader` and `SalesReturnFactsSource` emit exactly one fact per (item, lot) (register unique per item+code; balance PK item+warehouse+lot, single warehouse), never one per warehouse.
* N3 (remeasurement entry takes an actor): no adapter depends on the un-actored `ResolveAsync`.
* N4 (supplier-scoped GRNI gets nothing company-wide): no adapter involvement.

## Per-item status
| Item | Status |
|---|---|
| N-8 adapters (tracking facts, return facts incl. ReadLots, fulfilment reader, 4 all-scope/actor authorities, company-bound FX approval holder) | DONE, committed (docs: N8.md). Null-never-zero proved by 13 unit tests in `MasterSalesReturnAdaptersTests` |
| N-8 Sales PG behavioural test | DONE, COMPILED, NOT RUN: `tests/integration/.../Sales/MasterSalesDraftImmutabilityPgTests.cs`, 4 `[PostgresFact]` |
| N-9 atomic disabled-on-create | DONE without schema change: `IReportDesignStore.CreateAsync(..., ct, bool createDisabled = false)`, in-memory + SQL store (one transaction: insert header, version, disable at revision 2). 3 unit tests (`ReportDesignCreateDisabledTests`); PG class `MasterReportDesignerAtomicCreatePgTests` 3 `[PostgresFact]` COMPILED, NOT RUN. Local import switch = patch F6 (applies; patched tree: Reporting namespace 215 passed, 0 failed) |
| N-10a durable dedup | No authorized sink exists: request doc N10a-REQUEST-durable-alert-dedup.md (recommend derived read projection, no persistence); interim bounded dedup = patch F11 (applies; patched tree: Recurring namespace 259 passed, 0 failed) |
| N-10b expiry audit | Owner-decision doc N10b-OWNER-DECISION-reservation-expiry-audit.md (options A-D, recommendation A, not decided) |
| N-2 snapshot persistence | N2-REQUEST-durable-snapshot-migration.md complete (schema text, generator needs, privileges, tests, DP-02 registry text), UNAUTHORIZED, no Migrations file added |

## Patches (docs/evidence/lbm-m1c2/patches/), apply with `git apply` on the merged head
* F6-atomic-disabled-import.patch sha256 c93aa3a37039cf45a8378dacc2366a543f1d90642c7648a35804b3fbcfb7ff9b (ReportDesignService.SaveDisabledAsync, MasterReportPortableService.ImportAsync, MasterReportPortableServiceTests: the two failure-path tests replaced)
* F11-recurring-alert-dedup-bounded.patch sha256 349b742f68de6392e2751539e6801378c124474160618654d93714684a4ed231 (BoundedDedupSet, RecurringAlertObserver, new RecurringAlertDedupBoundTests)
* Old F5 and F7 patches are superseded: Local's head already contains those shapes.

## Tests actually executed (Hasm.Infrastructure.Tests, via the heavy-build lock; no PostgreSQL run)
* Targeted: MasterSalesReturnAdaptersTests + MasterReportPortableServiceTests 22 passed; patched-F6 Reporting 215 passed; patched-F11 Recurring 259 passed (all 0 failed, 0 skipped).
* Full unit run on the merged head (01a94a9fa): Total 7727, Passed 7724, Failed 3, Skipped 0. The 3 failures are exactly Local's known N-6 guards (PurchasingNoPostingScanTests, EngineCallerEnumerationTests, ReportDesignerFormulaTests: they enumerate source files and need allow-list entries for Local's own SQL files; not touched here, Cloud/lead follow-up).
* Integration project compile: see the last line of this file.

## Edits to existing files (Cloud-owned or necessary)
`ReportDesignStore.cs` + `SqlReportDesignStore.cs` (N-9, as briefed); `MasterReportPortableServiceTests.cs` one forwarding line in a test double; `RecoveryRecheckSourceTests.cs`: guard `TheSealedQuoteReaderIsReadOnlyAndNothingCallsItYet` renamed `...AndOnlyTheSalesReturnAdaptersUseIt` and allow-listed the two new read-only adapter files (all other assertions unchanged).

## DP-02 registry request text (backend.yml NOT edited)
Add `MasterSalesDraftImmutabilityPgTests = 4` and `MasterReportDesignerAtomicCreatePgTests = 3`, recompute the header total, only after discovery confirms the counts.

## Open items (owner/lead)
See N8.md "Open items" 1-7 (no tracked-return lineage while posting closed; earlier-return amounts not stored; foreign currency/override null; FX holder has no company; authority code mapping to confirm; ReadAlreadyReturned nullable patch; unbounded serial list), N10b owner decision, N2 migration authorization, F11 durable sink decision.

## NOT VERIFIED
Everything PostgreSQL (all SQL adapters, the 7 new PG facts), the sealed-quote read path through a real database, permission adapters against a real AccessService, wiring/DI (none done).
Integration project (Hasm.Database.IntegrationTests) compiled on the merged head with 0 errors.
