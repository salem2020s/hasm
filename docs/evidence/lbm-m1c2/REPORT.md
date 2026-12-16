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
| N-8 adapters (tracking facts, return facts incl. ReadLots, fulfilment reader, 4 all-scope/actor authorities, company-bound FX approval holder) | DONE, committed (docs: N8.md). Null-never-zero proved by 16 unit tests in `MasterSalesReturnAdaptersTests` |
| N-8 Sales PG behavioural test | DONE, COMPILED, NOT RUN: `tests/integration/.../Sales/MasterSalesDraftImmutabilityPgTests.cs`, 4 `[PostgresFact]` |
| N-9 atomic disabled-on-create | DONE without schema change: `IReportDesignStore.CreateAsync(..., ct, bool createDisabled = false)`, in-memory + SQL store (one transaction: insert header, version, disable at revision 2). 3 unit tests (`ReportDesignCreateDisabledTests`); PG class `MasterReportDesignerAtomicCreatePgTests` 3 `[PostgresFact]` COMPILED, NOT RUN. Local import switch = patch F6 (applies; patched tree: Reporting namespace 215 passed, 0 failed) |
| N-10a durable dedup | No authorized sink exists: request doc N10a-REQUEST-durable-alert-dedup.md (recommend derived read projection, no persistence); interim bounded dedup = patch F11 (applies; patched tree: Recurring namespace 259 passed, 0 failed) |
| N-10b expiry audit | Owner-decision doc N10b-OWNER-DECISION-reservation-expiry-audit.md (options A-D, recommendation A, not decided) |
| N-2 snapshot persistence | N2-REQUEST-durable-snapshot-migration.md complete (schema text, generator needs, privileges, tests, DP-02 registry text), UNAUTHORIZED, no Migrations file added |

## Patches (docs/evidence/lbm-m1c2/patches/), apply with `git apply` on the merged head
* F6-atomic-disabled-import.patch sha256 c93aa3a37039cf45a8378dacc2366a543f1d90642c7648a35804b3fbcfb7ff9b (ReportDesignService.SaveDisabledAsync, MasterReportPortableService.ImportAsync, MasterReportPortableServiceTests: the two failure-path tests replaced)
* F11-recurring-alert-dedup-bounded.patch sha256 0843cd2a5785dfd289ea132107e9ef140b44862c1eb2e77cb9421b0f819ae644 (BoundedDedupSet with an O(1) linked eviction queue: Remove unlinks its entry, so repeated failures stay bounded and a re-added key is never evicted early; RecurringAlertObserver, new RecurringAlertDedupBoundTests)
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


## Review round 1 (Opus, 18a47d9c: request changes) and fixes on claude/lbm-m1-cloud-3
* H-1 FIXED: `SalesReturnSnapshotMapper` no longer rounds. It reproduces the approved posting derivation exactly (discount percent 0: gross = net, discount = 0; otherwise gross = list x quantity exact, discount = gross - net; null unless net, gross, discount and tax are whole in base minor units and 0 <= discount <= gross). Tests: probe P1 (1.2345, 10 percent, qty 3 -> null), P2 (zero discount -> discount 0, not null), negative derived discount -> null, a read carrying both quote and failure -> null (P5).
* M-1 FIXED: F11 patch regenerated (see sha256 above); tests: capacity 10 with 1000 failing publishes keeps queue <= capacity and equal to the set, and a removed-then-re-added key is not evicted by a stale entry.
* L-1: recurring code now taken from `RecurringApiPermissions.View`. OPEN QUESTION for owner/lead (no code invented): the all-suppliers GRNI scope is answered by company-wide `company.purchasing.view`, but it exposes the company-wide GRNI ledger balance and close verdict; whether a dedicated, narrower code is wanted (and which catalogue entry) is an owner/lead decision. Mapping kept as is.
* L-3: stale-read caveat documented on `SalesReturnFactsLoader` (snapshot at load time; a future posting must re-read inside its own transaction and lock).
* L-4: N9.md class name corrected (`MasterReportDesignerAtomicCreatePgTests`), unit-test count corrected, N-2 numbering rewritten per D-668 (0083+ provisional; allocation is the lead's, not 0083 by default).
* L-5: the guard exemption in `RecoveryRecheckSourceTests` now compares exact repository-relative paths of the two adapter files, not EndsWith.
* L-6: NOT added. A failure AFTER the disable UPDATE inside the SQL transaction cannot be injected without a test seam in the store (no seam exists, and the single transaction makes any such failure roll back the header, version and update together by construction of PostgreSQL). Existing facts cover the failure before the update (hash mismatch leaves no design). No PG fact was added, so the registry note is unchanged: `MasterReportDesignerAtomicCreatePgTests = 3`.
F11 patched-tree Recurring run: 261 passed, 0 failed. Full unit run on this head: Total 7730, Passed 7727, Failed 3 (only the known N-6 guards), Skipped 0.

## Sales return contract change (owner requirement, applied on the Cloud base for Local A6)
`ISalesReturnFactsSource.ReadAlreadyReturned` now returns `SalesReturnAmounts?` (null = earlier returns unreadable/underivable, never "nothing returned yet"). `MasterSalesReturnApplication.Plan` refuses with `sales_return_cost_not_provable` when the snapshot OR the cumulative amounts are null, BEFORE the proportional plan; no zero is ever substituted and nothing null reaches the plan (the quantity rules keep precedence through the same eligibility check). `SalesReturnFactsSource.ReadAlreadyReturned` is null unless the loader PROVED no earlier return (derived returned quantity of the line is exactly 0), then zero. Patch of the Local-owned files against 3a741ace: patches/A6-sales-return-unknown-cumulative-null.patch sha256 98779131f34ee27f23989c1aa106364e6ca43f72663c7c9a36366ca58f2b4fd2 (the same change is already committed on this branch). Tests: 2 application tests, 2 adapter tests; mutation (null replaced by zero) fails 2 tests, reverted. Full Hasm.Infrastructure.Tests: Total 7734, Passed 7731, Failed 3 (only the known N-6 guards), Skipped 0. Both integration projects (Hasm.Database.IntegrationTests, Hasm.Api.Tests) build with 0 errors (checked before this contract change; unit-level only after).
