# LW-M6 Cloud integration notes (branch `claude/lw-m6-integration`)

Base: `local/LW-M6` exact head `761a6341ebe5a349216adea3a612c103ac57d15e` (54 files), merged with `origin/main` `854c980d`. Review: `docs/review-records/LW-M6-review.md` (branch `docs/review-lwm6`, Opus, request changes: M-1, M-2, L-1..L-10).

## Done in this integration
| Finding | Status |
|---|---|
| Program.cs (2 lines) | Accepted as delivered (add-only, merges cleanly). |
| M-2 error-code parity | FIXED. Real AR/EN texts (`messages.errors.ts`) for every reachable operational-report and designer code incl. `stale_revision` (generic "record changed elsewhere" text, also valid for its other use in the migration stage), `format_required`, `statement_*`, `report_too_large`, `chart_*`, `formula_*`, `design_*`; `previous_period` and `previous_year` are filter VALUES of the designer producers, listed in `NOT_A_CLIENT_CODE` with that reason; two stale reviewed reasons removed (`statement_currency_mismatch` now has a text, `stale_revision` likewise). `errorCodes.test.ts` 22/22. |
| M-1 designer run bypassing the export gate and audit | FIXED (small change, existing gate and audit reused): `Run` calls `ExportGate.TryEnter(user)` (429 `export_rate_limited`/`export_busy`, Retry-After) before the engine, and `ReportExportService.AuditInlineDeliveryAsync` (same `Exported` record as a file, `fmt=json`) BEFORE the body is built; an audit failure propagates, so nothing is delivered unaudited. Pinned by `ReportDesignerEndpointWiringScanTests`. Still 501 until a store is registered. The real HTTP behaviour is only testable with the store (store slice). |
| L-1 E2E number clash | FIXED: preferences spec renumbered `e2e-019-preferences.spec.ts` (tests E2E-019a/b), `docs/E2E-FULLSTACK.md` rows 018 then 019, evidence references updated. |
| L-2 unknown query on `/definitions`, `/designs` | FIXED (400 `invalid_request`), pinned by the scan test. |
| L-3 `if()` with a missing operand | FIXED fail closed: the whole `if` is null; unit test `If_with_a_missing_operand_in_the_condition_is_null_never_the_else_branch`; contract sentence extended. |
| L-10 unknown cheque state mapped to `endorsed` | FIXED: `Endorsed` is explicit, an unmapped state throws (500, never a mislabelled row); scan test covers every enum value. The same fallback exists in the pre-existing `ChequeReadEndpoints.StateName` (main, not touched). |
| L-9 `STATE.md` stale | REFRESHED. |
| Registry (DP-02, raise only) | Separate `protected(registry)` commit: 7 classes 5+3+5+3+4+6+5 = 31 (recounted `[PostgresFact]` from source, no theories). Header: exact class sum of this merged file 3316 (560 classes, parsed) + 31 = 3347. Batch E (#798) raises the same base to 3352 (3316 + 36, parsed from `origin/claude/batch-e`): at the later merge the header must be reconciled to 3316 + 36 + 31 = 3383. NOT executed on PostgreSQL; hosted CI / `cloud-validate.sh` decide. |

## Follow-ups (recorded, not done)
- L-4 money subtotal restriction: running balances and opposite-class balance-sheet lines can be subtotalled; mark non-additive columns in the base definitions.
- L-5 `InMemoryReportDesignStore` (with the `TamperBody` hook) is in the production assembly, not registered; move to the test project or guard it (`internal` plus `InternalsVisibleTo`) with the store slice.
- L-6 a shared design's `GET` shows the owner's stored filter defaults (ids only) to every user with run permission; UI/owner note.
- L-7 the cheque report pages the read service by offset without a snapshot (duplicate or skipped cheque possible under concurrent inserts); needs a snapshot or keyset paging.
- L-8 two decimal formats (`0.######` in statement JSON, `0.0000` elsewhere) and 4-decimal display of formula divisions: align with `NUMBER-FORMATTING-POLICY.md`.
- L-9 the two-company HTTP isolation test (N-12) comes with the migration; `PG-RUNS.md` lacks `--list` discovery and TRX references (hosted CI replaces it).
- The pre-existing `ChequeReadEndpoints.StateName` fallback (see L-10).

## Owner decisions required (NOT applied)
Copies with hashes are kept under `docs/owner-requests/` (originals in `docs/evidence/lw-m6/P5/`); neither request contains an SQL draft (both are specifications for Cloud to turn into an exact reviewed migration):
| Request | File | sha256 |
|---|---|---|
| 3 new permission codes `company.reportdesigner.design|run|share` (no preset) | `docs/owner-requests/LW-M6-CATALOG-REQUEST.md` | `9cfea49e6f63fe29a8a87be86512ea727be3252763116627724c75b5ea637dee` |
| Company migration: tables `ReportDesign`, `ReportDesignVersion`, guards, runtime grants, audit ids 1114-1117 (unused on main at review time; allocate in `docs/INTEGRATION-STATUS.md`) | `docs/owner-requests/LW-M6-MIGRATION-REQUEST-1.md` | `39dab9bb6c90594bad71d4c7fab372a752217a026e79fad0b3fad05d225cafc7` |

Further owner decisions (from NEEDS N-2, N-6, N-7, N-8, N-10): (1) whether to add `*.export` permission codes for the tax, receivables and cheques reports (reviewer recommends yes, for consistency with the ledger, statements and stock reports; today the view permission plus the export gate authorizes bulk files); (2) the sign convention and classification for the receivables/payables statement entry source (Q-PT-4, with 3.15/3.16; the statement stays 501); (3) confirm round-half-away-from-zero for designer formulas (reviewer: consistent with pricing, tax and costing). Until the owner authorizes the catalog and the migration the designer stays 501 and the designer UI waits.
