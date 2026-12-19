# PostgreSQL expected-count registry request for the company chain 0078-0086 (DP-02 bookkeeping; NOT applied)

`.github/workflows/backend.yml` is protected and is NOT edited here. Date 2026-12-15. Counts below come from source discovery (`grep -c '\[PostgresFact\|\[PostgresRoleFact'` per class on the patched throwaway tree: S6 + chain + pins); nothing was executed (PG NOT RUN).

## 1. Result of the discovery: no new PostgreSQL class exists for the chain

No class under `tests/integration` exercises the real tables or guards of 0078, 0079, 0080, 0081, 0082 or 0086 (searched for the dictionary types, the table names and the migration numbers; the only hits are the placeholder and map plumbing files). The existing designer classes run on an in-memory store (`ReportDesignerPgBase`), not on the 0078 tables. Therefore **no registry line can be raised or added from discovery, and none is proposed with a count**; inventing counts would break the "counts verified against source" rule. The chain migrations are exercised by the existing whole-database classes (every company-migration test applies 0001-0086), by `CompanyRuntimePrivilegesCompletenessTests` (unit) and by the pins below.

## 2. Registry rows that stay as they are (counts unchanged by the pins patch)

The pins patch edits assertions only (no fact added or removed), so these existing rows keep their counts: BranchTests, ChartTests, CompanyConfigurationTests, CompanyProvisioningTests, CompanyRuntimeIsolationTests, CompanyRuntimeTests, ExecutionIntegrityTests, FiscalTests, PurchaseFoundationTests, WarehouseTests. Related, unchanged: ReportDesignerRunTests 6, ReportDesignerIsolationTests 5 (in-memory store; registered already). The new unit file `CompanyChain0078To0082ColumnUpdatePinTests` (5 facts, review L-1) is in the unit project, which the registry does not cover (unit total measured 6325 = 6320 + 5).

## 3. Proposed classes to AUTHOR before any registry line (names only, no counts)

These are the minimum PostgreSQL classes that would let the chain's guards be validated on a real cluster; each registry line is added raise-only (DP-02) with its discovered count when the class exists, in the same PR as the class:

| Migration | Proposed class (to author) | What it must prove |
|---|---|---|
| 0078 | ReportDesignStoreGuardTests | version rows immutable; header frozen columns refused; runtime role UPDATE only on the 7 listed columns |
| 0079 | StockReservationResolutionTests | request/approval/selected-set insert-only; same-transaction approval refused; different approver; release_kind 2 needs a current-revision resolution_ref; idempotency scope and fingerprint |
| 0080 | RecurringTemplateGuardTests | frozen columns refused; skip table insert-only; pause/end-date updates allowed |
| 0081 | ReversalDimensionGuardTests | PA-3 reversal refused when a dimension allocation differs |
| 0082 | FxRateSourceGuardTests | FxRateKind insert-only and seeded 1,2,3; kind-dependent rules; decision evidence immutable after the status leaves 1; decision clock |
| 0086 | AuditUploadEvidenceIndexTests | the index exists and the audit evidence lookups use it (plan check) |

Until they exist the chain's runtime behaviour stays NOT VERIFIED on PostgreSQL (see INDEX.md). The lead decides whether to author them (a Cloud or Local PostgreSQL task via the sanctioned entries) before the merge or to accept the existing whole-database coverage plus unit pins.

## 4. Pin-count arithmetic the lead needs for the owner request

Pins patch sha256 `f6b089430235b1535b767b2da2aa4ba906080b462a90eae6541d91bb7b0567b6`. Final top version 86 (0077 and 0083-0085 real): every journal count 75/76 becomes 86, the scratch `Extra` migration is `0087_extra` so it stays above the top, `[77]` becomes `[87]`, 77L becomes 87L and 76L 'bad' counts 86L.
