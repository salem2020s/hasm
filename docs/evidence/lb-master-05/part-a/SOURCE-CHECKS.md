# MASTER-05 PART A: source checks actually run (2026-12-16)

Worktree `/home/user/wt-m5a`, branch `claude/lb-master-05-prep-a`, base `origin/feature/batch-1-2-cloud` @ `3318aadd2` (fetched first). Only read commands were run (git, ls, grep, sed, node `scripts/ops/hasm-query.js ready`). No build, no test, no PostgreSQL, no network beyond `git fetch`.

| # | Question | Command (abridged) | Result |
|---|---|---|---|
| 1 | Is the m3-wiring merged into the base | `git log --oneline -12`; `docs/evidence/m3-wiring/WIRING-NOTES.md` | yes (`95b7586a2`, `b02a69cec`) |
| 2 | Recurring scheduler tick present | `ls Recurring/Scheduler`; read `RecurringScheduler.cs` lines 1-140 | `TickAsync`, `SweepAsync`, in-memory lease only, "no hosted service, nothing wired" |
| 3 | Retry route state | `RecurringEndpoints.cs` lines 26 and 59-70; `RecurringEndpointTests.cs` lines 108, 154 | 501 `recurring_retry_not_available`; tests pin 501 and `recurring_not_enabled` |
| 4 | Engine retry/stale policy | `RecurringRunEngine.cs` lines 5-13, 39-57, 120-153 | `IRecurringRunStore.RetryAsync`, `MaxAttempts` 3, stale 30 min, bounded retry inside `RunDueAsync` |
| 5 | D-663 text | `grep -n "^| D-663" docs/DECISIONS.md` | l.654: submit-into-approval, catch-up 0..31, 30-min stale claim, bounded idempotent retry |
| 6 | Any recurring hosted worker | `grep Recurring.*Worker` over `src/backend` | none |
| 7 | Hosted service ownership | `docs/evidence/lw-batch1/CLOUD-DEPENDENCIES-CONSOLIDATED.md` B-5 | "hosted service is Cloud's" |
| 8 | LW-M15 delivered | `find docs/api-reference docs/admin-guide -type f \| wc -l` = 48; `lw-m15/COVERAGE.md` | 397 of 488 routes documented; `FINAL.md` R-3 39/39 |
| 9 | Receivables/cheque/allocation route state | `Program.cs` lines 63-67, 160-163, 214-215; `ReceivablesReadEndpoints.cs`, `ReceivablesStatementEndpoints.cs`, `OpenItemsExportEndpoints.cs` | read routes wired; cheque and allocation writes mapped but closed (501) |
| 10 | Payables permission codes | `grep payables PermissionCatalog.cs` | none |
| 11 | Aggregation permission codes | `grep aggregation PermissionCatalog.cs` | none |
| 12 | Concurrency tests at service level | `grep -c "WhenAll\|concurren\|Parallel"` in `ChequeRegisterTests.cs`, `AllocationRecordTests.cs` | 7 and 14 |
| 13 | SRS 19/21 gaps | read `lw-m18/T-QA-003-INVARIANTS-MATRIX.md` in full | 8 invariants, 10 scenarios, gaps G-1..G-8 |
| 14 | D-214 test composition scope | read `docs/local-worker/D214-TEST-COMPOSITION.md`; `ls tests/support` | helper exists; usable by Local through `local-pg-test.sh`; LOCAL EVIDENCE only |
| 15 | Recurring closed-period test exists | `grep -i "closed\|final" Master2Recurring*PgTests.cs` | only a skip-reason string; no closed-period fact |
| 16 | 3.12 rotation drill | `ls Attachments`; `docs/PHASE-3.12.md` lines 28, 37, 56 | rotation drill exists in `AttachmentTests`; remainder is activation and purge |
| 17 | 4.6 alert pieces | `ls Alerts Diagnostics Inbox`; `AlertDispatchRegistration.cs` | evaluator, snapshots, channel exist; registration "NOT CALLED ANYWHERE" |
| 18 | GRNI read session | `Master2GrniReadAdapter.cs` lines 1-35; `grep class SqlSupplierInvoiceClearingReader` | interfaces exist, no SQL session implementation in `src` |
| 19 | N-22, N-23 | `docs/evidence/lb-next/NEEDS.md` | open, owner Cloud |
| 20 | Linux files | `find deploy/linux scripts/linux docs/runbooks/linux -type f` | 9 + 5 (+ tests) + INSTALL.md |
| 21 | V3 differences not on base | `git diff --stat 3318aadd2...origin/local/LW-V3 -- deploy scripts docs/runbooks tests` and `-- scripts/linux/tests/test-linux-package.sh src/backend` | `test-linux-package.sh` +44, `RecurringScheduler.cs` +18, `CostOfSalesDerivation.cs` +6 still differ; most V3 test files are on base (`ls`) |
| 22 | V3 review verdict | `local-v3-delivery-9ac163e7b-review-2026-12-15.md` | request changes; non-UI paths "safe by path"; M-1 UI open |
| 23 | Load-test harness | `ls tools/loadtest`; `tools/loadtest/README.md` | stages 1-3 and `perf` exist; one-command baseline `scripts/perf/run-baseline.sh`; no absolute assertions |
| 24 | Local PG entry | `ls scripts/test-pg` | `local-pg-test.sh`, `local-pg-gate.js`, `cloud-validate.sh` present |
| 25 | M2/M3 Lows | `lbm-lb-master-02-full-review-2026-12-16.md` rows L-01..L-10; `lbm-03-delivery-review-2026-12-16.md` | listed in S-1 |
| 26 | `PostgresRoleFact` exists | `grep -rln PostgresRoleFact tests` | yes (3 files) |
| 27 | PR-636 L-1 survivor still unpinned | `grep -rn TrackingLineCurrentSet tests -l` | no test file references the type (NOT VERIFIED that no indirect test pins it) |
| 28 | 3.8C S6 | `docs/PHASE-3.8C-IMPLEMENTATION-PLAN.md` lines 51, 150, 184; `ls Inventory/TrackedReturns` | BLOCKED on OQ-5; one file |
| 29 | CDF enumeration | `lw-m18/CDF-ENUMERATION.md` | 18 of 28 named; rows 19-28 not determinable |
| 30 | Reservations | `docs/COORDINATION.md` (d), (l) rows read; Codex-owned frontend files named in (d) | A1/A2/A3 paths are not in any active row beyond the Local rows cited; a new `LW-M5-*` row is needed |
| 31 | Effort plan rows used | `docs/evidence/effort-plan/EFFORT-PLAN-2026-12-16.md` A.2 | T-ADM-004, T-QA-001/002/003/005/006/008, T-LNX-*, T-ADM-005/006, T-PRT-002, T-AR-004, T-ACC-010 compared with source |
| 32 | `hasm-query ready` | `node scripts/ops/hasm-query.js ready` | 6 ready items (3.8C, 3.8D, 3.12, 3.13, 4.0, 4.1), none an independent Local backend phase |

NOT VERIFIED (not run): compilation of any proposed path; whether engine/test pins forbid additive edits to `RecurringRunEngine.cs` (to be checked by A2 with the unit project first); NuGet offline restore on the WSL host; WSL features (systemd, nginx); presence of Cloud branches editing S-1 files; any spec-count pin for `e2e-lwv3-*`; hosted CI.
