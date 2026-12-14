# Workflow metrics (Local-First Phase-Based workflow vs per-task-PR baseline)

Baseline (per-task PR workflow, 2026-12-10, source: docs/RESTART-HANDOFF.md of that day): 40 PRs merged to main in one day (`git log --first-parent --merges --since=2026-12-10T00:00Z`), each with its own hosted CI cycle, independent review record and merge-main/registry churn. Remote CI runs per PR, waiting time and token use per merged unit: NOT MEASURED for the baseline; fill from `gh api repos/salem2020s/hasm/actions/runs` and session records when first available.

| Batch | Functionality delivered | Local test duration | Remote CI runs | Waiting time | PRs | Tokens (approx.) | Notes |
|---|---|---|---|---|---|---|---|
| BATCH 1: batch/inert-backend-1 (inert, migration-free): 3.18(b) FX arithmetic + 3.19 cheque state machine, 3.23(a)(b)/3.24(a) reporting, 4.4 preflight + live-facts reader, 3.8E subtotals, 3.20(b)/3.21(b)/3.22(b) cash/recurring/inter-branch logic, S4d-8 R2 sealed-quote reader (D-555), central FX rate validator (D-556), checkpoint policy docs | Local (2026-12-10/11, one machine): docs-traceability, ci-guard, secret-scan, dependency-scan PASS (0-6 s); guard-selftest PASS 101 s; errorcodes-parity PASS 8 s; frontend-build-test PASS 264 s (442 tests); backend-build-test PASS 440 s (unit 3538 + Api 395, all schema checks); postgres-integration PASS 5375 s test time (90 min incl. build): 3050/3050 passed, registry 2994 found = 2994 expected, none skipped (isolated 5433 cluster; after the final merge of main the registry is 3007, re-verified for Cash, RecoveryRecheck, DimensionSummary, TaxReport, UpdateLiveFacts, StockMovementReport classes: 208/208 passed; backend-build-test PASS again 183 s). SKIPPED/NOT RUN locally: e2e-smoke and ui-geometry (Playwright Chromium download blocked by the proxy; frontend sources unchanged except two message texts), desktop-build (gdk-3.0 system libraries missing), e2e-fullstack, merge-gate, picomatch artifact inspection (hosted only) | 0 so far (no PR opened by the batch agent) | Four real defects found and fixed locally before any push to CI: RecoveryRecheckTests hash-flip flake (a hash starting with 0), missing AR/EN texts for two new error codes (errorcodes-parity), update-preflight not classified in ApprovalRouting (PrivilegeRoutingTests), FxDifferenceArithmetic duplicating the rate range check (ExchangeRateValidatorTests guard); one container restart lost one background run | not measured | 0 (batch PR to be opened by the lead) | not measured | First batch row. Registry bookkeeping per DP-02 (5 classes added, 1 count raised 4 to 5, header 2976 to 3007 after merging main twice); ci-guard reports no weakening. |
| BATCH 2: batch/docs-tooling-2 (docs + local tooling; no backend code, no migration) | local-ci e2e/geometry/desktop wiring, agent limit 8, owner package files, ESC-1/ESC-2 design, plan 3.16-3.27, all collected review records, PR 734/738 archives, handover docs | Local (2026-12-11): `bash -n scripts/ops/local-ci.sh` OK; `local-ci.sh --fast --base origin/main`: docs-traceability 0 s, ci-guard 1 s, secret-scan 0 s, guard-selftest 110 s, all PASS; check-docs, check-qa, ci-guard --base origin/main PASS. Not run (docs-only): backend, frontend, postgres, e2e | 0 | not measured | 0 (batch PR to be opened by the lead) | not measured | Registry and test counts unaffected. |

Batch 1 revalidation after the independent review (head after this commit): R2 split out (H-1), reworked on its own branch and merged back; review fixes M-1/M-2/L-1..L-6 applied. Local, same machine: docs-traceability, ci-guard, secret-scan, guard-selftest (55 s), errorcodes-parity (8 s), frontend-build-test (175 s), backend-build-test (165 s) PASS; postgres-integration full run PASS 3069/3069 (registry 3013 found = 3013 expected, none skipped, 57 min total, test time 3453 s) on the isolated 5433 cluster. e2e-smoke, ui-geometry, desktop-build, e2e-fullstack, merge-gate and picomatch artifact inspection remain SKIPPED locally (hosted only). Remote CI runs: 0.

Local-CI wiring (feature/local-ci-e2e, 2026-12-11, main 5cb22548, shared machine, one heavy run at a time): previously SKIPPED checks now run locally and PASS: e2e-smoke 310 s, ui-geometry 114 s, e2e-fullstack 729 s (local mode, private netns, own 5433 cluster), desktop-build 236 s (after `apt-get install` of the Tauri Linux libraries). Still hosted only: merge-gate, picomatch-artifact-inspection. Details and caveats (Chromium revision shim, font sensitivity): docs/LOCAL-CI-PARITY.md. Remote CI runs: 0.

## Measured session figures, 2026-12-13 (added 2026-12-13; each figure labelled MEASURED, DERIVED or NOT MEASURED; no invented numbers)

Sources: GitHub REST (`actions/runs`, `actions/runs/<id>/jobs`, `pulls/<n>`), `git log origin/main --first-parent`, `docs/evidence/local-pg-benchmark/*.json` on branch `claude/local-pg-runner`, the owner-reported Local run quoted in the brief. Read about 21:20Z; runs marked "in progress" are not final.

### A. This session's PRs (#790-#794)
| PR | Scope | Opened (UTC) | Merged | Heads / hosted cycles seen | Result |
|---|---|---|---|---|---|
| #790 | C-5 guard hardening + Lows (consolidated, replaces #788, #789) | 19:39 | 20:46:55 (67 min open, MEASURED) | 2 heads (`aa973c2d`, `efcee52c`): first cycle Backend failed after 18.3 min, Merge gate failed, second cycle all green | merged |
| #791 | LW-M1 integration (3.8E/3.23, 4.4) | 20:21 | open | 2 heads (`02d7184f` cancelled by a newer push, `e87bf903`): all required jobs success on `e87bf903`, Merge gate success 21:18:52 (31.7 min after start, MEASURED) | open, mergeable_state clean |
| #792 | LW-M2 integration (R4, R5, 4.2 L4b/c) | 20:39 | open | 3 heads (`def1c18f` parity failure then cancelled; `0d4093a5` parity failure; `7f0ead53` in progress) | open, Backend/Merge gate not final |
| #793 | 324 aggregation endpoint | 21:05 | open | 1 head `e46272c6`, in progress | open |
| #794 | LW-M3 integration (3.21, 3.20, 3.26) | 21:14 | open | 1 head `56618044`, in progress | open |
Total heads with hosted runs for these PRs: 9 (DERIVED from run lists: #790 2, #791 2, #792 3, #793 1, #794 1). Reruns of the same run id are not visible in this list (NOT MEASURED).
Two of the extra cycles were avoidable-class failures (Error-code parity on #792 heads, Backend failure on #790's first head): they are the reason the Local-First rule asks for a full local validation before the PR; whether local-ci was run for those heads is NOT VERIFIED here.

### B. Per-job wall-clock on hosted CI (MEASURED, started_at to completed_at)
| Run | Backend workflow total | backend-build-test | pg-shard 1 / 2 / 3 / 4 | postgres-integration (verify) | E2E full-stack |
|---|---|---|---|---|---|
| #790 `efcee52c` (run 49157846444) | 25.2 min (20:10:19-20:35:22) | 284 s | 977 / 1326 / 930 / 1364 s | 132 s | 972 s (run 49157846438) |
| #791 `e87bf903` (run 49161803407) | 31.1 min (20:47:12-21:18:26) | 230 s | 1586 / 1286 / 1421 / 990 s | 131 s | 16.4 min (run 49161803530, 20:47:12-21:03:36) |
Merge gate (all required): 25.4 min for #790, 31.7 min for #791 (MEASURED). Slowest pg-shard dominates: 1364 s and 1586 s. Verification workflow 0.7-2 min; Error-code parity 0.3-0.7 min (MEASURED from run lists). The variation between the two runs (25 vs 31 min) is not explained (shared runner load NOT MEASURED).

### C. Local validation durations
| Item | Value | Label |
|---|---|---|
| Cloud PostgreSQL subset benchmark (`cloud-validate`/`benchmark-run.sh`, shard 2 of 32, 1 worker, 14 test classes, 48 tests, 48 passed, same commit `0ac1236a`, same host) | run1: wall 506.03 s, test window 316.88 s; run2: wall 993.09 s, test window 340.25 s; run3: wall 349.87 s, test window 271.73 s | MEASURED (JSON on `claude/local-pg-runner`); verdict "SUBSET PASS", not a full-suite result; wall variation 349.9-993.1 s (2.8x) with machine-wide PSI cpu up to 87.59 and loadavg up to 12.97 in run1 (other agents running), so wall time is load-dependent |
| Owner-reported Local PG run | 158 s test time, 285.038 s wall | OWNER-REPORTED, not independently verified; scope of tests not stated in the brief |
| `Hasm.Infrastructure.Tests` unit project | "about seconds" per the brief; unit totals reported in PR bodies: 4821 (#787 branch), 5038 (LW-M3 Local evidence) | seconds duration NOT MEASURED here (no run executed by this task); counts DERIVED from PR bodies |
| Earlier full local PostgreSQL suite (Batch 1 rows above) | 5375 s test time (90 min incl. build), later 3453 s test time (57 min total) | MEASURED (rows above, 2026-12-10/11) |
| Hosted full PostgreSQL (4 shards, parallel) | slowest shard 1364-1586 s (about 23-26 min) | MEASURED (section B) |
Reading (DERIVED): a full hosted PostgreSQL pass (about 25-31 min wall for four parallel shards) is about half of the 57-90 min full local run on one machine, but a subset on one worker takes 6-17 min wall here. No saving is claimed beyond these measured pairs; costs of agent attention and tokens are NOT MEASURED.

### D. PR counts per day (MEASURED: `git log origin/main --first-parent --merges`, Vienna time zone, so a few PRs near midnight may belong to the adjacent UTC day)
| Day | Merges on main |
|---|---|
| 2026-12-10 | 39 (local-time count; the UTC GitHub count in `docs/PROGRESS-HISTORY.md` is 44, same day) |
| 2026-12-11 | 10 (UTC GitHub count recorded as 11 in the history) |
| 2026-12-12 | 4 |
| 2026-12-13 (to 21:20Z) | 29 (the merged list starts at #757; many are small docs/review/Low-fix PRs) |
Days before 2026-12-10 within the last 14 days: first-parent history in this clone starts 2026-12-07 per `PROGRESS-HISTORY.md` ("shallow"); `git log --since=2026-11-30` returned only the four days above, so 2026-11-30 to 2026-12-09 come from `docs/PROGRESS-HISTORY.md` (GitHub REST, previous reconstruction): 12-01 32, 12-02 46, 12-03 45, 12-04 36, 12-05 37, 12-06 39, 12-07 32, 12-08 30, 12-09 43 (carried over, not re-measured today). 13-day total (12-01 to 12-13) = 32+46+45+36+37+39+32+30+43 + 44 (UTC) + 11 + 4 + 29 = 428 (DERIVED, mixed time zones). Mean about 33 per day, but the trend is 37 (12-04..12-10 old workflow mean) to 10, 4 (batch days) and 29 on 12-13 (integration plus docs).
Comparison with the per-task-PR baseline above (40 PRs on 2026-12-10): the batch workflow changed the PR rate per day (4-10 on batch days) but 12-13 returned to 29 merges because of many small review/doc/Low-fix PRs and integration PRs; PR count is not progress (see `docs/PROGRESS-HISTORY.md` Table B).

### E. Review and wait times (DERIVED where shown)
- #790: opened 19:39, merged 20:46 (67 min), including one failed CI cycle and one re-push (MEASURED).
- #791: independent Opus reviews exist for `02d7184f` and a record for `e87bf903` exists on branch `docs/review-pr791-e87bf903`; review duration NOT MEASURED. CI wait on the final head: 31.7 min (MEASURED).
- #792-#794: reviews exist on branches `docs/review-pr792-*`, `docs/review-lwm3-integration`, `docs/review-pr794-56618044`; durations NOT MEASURED. Open times at read time: #792 about 41 min, #793 about 15 min, #794 about 6 min (DERIVED).
- Token use per PR or per batch: NOT MEASURED.
- Hosted CI minutes consumed (billing) : NOT MEASURED; per-run job minutes can be summed from `actions/runs/<id>/jobs` but only two runs were read in full.

### F. Batch recommendation input
Four PRs (#791-#794) each carry a separate registry-header raise (3289, 3286, 3291, 3299), so sequential merging forces a merge of `main` and a new 25-32 min hosted cycle after each (DERIVED from section B). Consolidating them into one head means one cycle (about 31 min measured for #791's size) instead of up to four (about 100-125 min of serial CI wall time, DERIVED), at the price of one combined full-diff review. See `docs/ROADMAP-RECONCILIATION-2026-12-13.md` section 7.

### G. PR #796 (Batch D), added 2026-12-13 after the merge (MEASURED from `gh api` unless marked)
- PR #796 `claude/batch-d` (72 files, +5749/-15): opened 21:47:14Z, merged 22:27:01Z = 39.8 min open; merge commit `152851e2`. It replaced #792, #793 and #794 (closed as superseded).
- Hosted cycle: one head, `a40adf27`, one cycle. Backend workflow 27.7 min (21:47:17 to 22:14:58), E2E full-stack 15.8 min (to 22:03:05), Merge gate 28.5 min (to 22:15:46); merge 11.2 min after the gate went green.
- Backend jobs (run 49168242383): backend-build-test 219 s, pg-shard 1 / 2 / 3 / 4 = 1095 / 1070 / 1481 / 1054 s (slowest shard 1481 s = 24.7 min), postgres-integration verify 118 s. Compare #790 (1364 s slowest) and #791 (1586 s slowest): the batch with +27 registry PostgreSQL tests (+5 classes, header 3289 to 3316) was not slower than the two single-source runs.
- Consolidation effect (DERIVED from measured runs): the three replaced PRs had 5 heads with hosted runs (#792 3, #793 1, #794 1; some runs were still in progress when read, so their durations are not used) against 1 head for #796, so at least 4 hosted cycles (each about 25-32 min of Backend wall clock) were avoided; had #792-#794 been merged serially, each later PR would additionally have needed a merge of `main` and a fresh cycle on top of the registry-header conflict (not measured). Serial wall-clock estimate: 3 final cycles x about 28 min = about 84 min versus 28.5 min measured (about 55 min saved, DERIVED, one-sided). From the first open time of #792 (20:39Z) to merge of the batch (22:27Z) is 108 min (MEASURED).
- Combined independent Opus review record `docs/review-batch-d` bound to `a40adf27`; review duration NOT MEASURED. Tokens NOT MEASURED.
