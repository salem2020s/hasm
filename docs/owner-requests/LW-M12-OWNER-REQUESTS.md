# LW-M12 owner requests (consolidated; nothing here is applied)

Source: Local delivery LW-M12 (`origin/local/LW-M12` f3badbb6) and its two independent Opus reviews. Each item below needs the owner's exact-hash authorization or decision; until then the behaviour stays disabled or fail-closed. No SQL, migration or protected file was changed by the Cloud intake of LW-M12 other than the DP-02 registry bookkeeping commit.

## 1. Migration request (system/company schema): durable recurring template, pause and skip (MIGRATION-REQUEST-1)
Source: `docs/evidence/lw-m12/M-B/MIGRATION-REQUEST-1.md`. Purpose: today only `recurring_run` (company 0073) exists; management of recurring documents needs a durable `recurring_template` (id, company-local rule unit/every/start/end, time zone, document type and payload reference, paused flag, revision, audit columns), a `skipped` run status with reason and actor, and `paused_at/by`. Invariants: one run per (template, cycle) stays; skip only for a cycle without a produced document; paused templates are not claimed; each change one audited transaction; runtime role INSERT/UPDATE, no DELETE. Rollback: drop table and status value (no data loss before activation). Required tests: unique/idempotency, skip-vs-produce exclusivity, grant matrix, isolation. Cloud drafts the exact SQL and the generator only after the owner's decision on N-321-1/2 and AR-34 (auto-approval). NOT drafted here.

## 2. Protected CI request (M-C): register the stage 3 node tests
Source: `docs/evidence/lw-m12/M-C/CI-REQUEST.md`. In `.github/workflows/backend.yml`, in the step that runs the load-test node tests (`node --test ... smoke.test.js`), append the six files `tools/loadtest/tests/stage3-{foundation,writes,mixed,contention,step,bulkseed}.test.js`. After the Cloud review the suite is 97 tests (the review added one test). Protected file: needs the owner's explicit instruction (the `ci-change-approved` label is applied by the owner). Not applied.

## 3. Owner decisions that keep behaviour disabled
| ID | Question | Effect while open |
|---|---|---|
| N-326-1/3/7/8, N-326-9, N-326-10 | print template vocabulary, paper sizes, barcode set, final-only printing, account label (printed lines show account ids until a label provider exists) | printing works only for holders of the four new permissions (nobody by default); account ids are printed |
| (M-A) PRESET | grant of `company.printtemplates.*`, `company.reconciliation.{import,match,review,acknowledge}`, `company.recurring.{view,retry}` to a role | nobody holds the codes (no preset); a reviewed preset migration is its own owner-authorized change |
| N-320-2..5, V-37, 0074 | bank reconciliation CLOSE and DECIDE, statement source store (import answers 501 until a durable `IStatementSourceStore` exists) | no close/decide route, import 501 |
| N-321-1/2, AR-34 | recurring auto-approval and the engine-side retry/requeue | manual retry answers `501 recurring_retry_not_available` |
| TR-4.6-BUNDLE-AUDIT-APPROVAL | whether the support bundle command may read the system database (schema levels) | Admin wiring patch is NOT applied (see INTAKE.md) |
| OD-PERF | stage 3 load thresholds are PROPOSALS (`verdict: null`); no reference-hardware run exists | no performance claim |

## 4. Installer execution split (OWNER-2026-12-14-INSTALLER-SPLIT)
`Installer/Execution/**`, `Installer/Uninstall/**`, their unit tests and the M-D P1/P2 evidence were moved to branch `claude/lw-m12-installer` (own PR). Needs from the owner: the exact-hash authorization of the protected-test patch `docs/owner-requests/PLAN-EXECUTION-INSTALLER-EXEMPTION-PROTECTED-CHANGES.patch` (request on that branch), and Windows target-platform validation before that PR merges. Nothing in this PR depends on it.
