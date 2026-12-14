# M-C results (LW-M10: 5.1 stage 3 load harness)

Delivered vs planned: P1 foundation (volumes, invariants, validity flags), P2 writes W1/W2/W4 (W3/W5 reported not implemented), P3 mixed runner, P4 contention C1/C2/C4 (C3 not implemented), P5 step/endurance/growth, P6 bulkseed and markers, `docs/PERF-LOAD-STAGE3.md`, `CI-REQUEST.md`, `NEEDS.md`. Commits: 97e4b8c9, 06cccef9, 50777b7a, cd862a15, P5 and P6 commits (see git log). No existing file changed except none: only new files (plus new files under allowed paths).

Tests (all seen):
- stage 3 node tests: foundation 10, writes 5, mixed 9, contention 6, step 10, bulkseed 9 = 49 passed.
- Whole node set (perf, smoke, soak + stage3): 96 passed, 0 failed, 0 skipped.
- Regression after M-C: `Hasm.Infrastructure.Tests` 5319 passed; `Hasm.Api.Tests` 441 passed; PG classes of M-A and M-B, one run each, executed == expected, skipped 0: DocumentPrintServiceTests 9, PrintEndpointTests 7, BankReconciliationEndpointTests 9, RecurringEndpointTests 6, ReconciliationIsolationTests 4, RecurringIsolationTests 3.

Mutation checks: unbalanced trial balance, numbering gap, duplicate number, lost update, double post, deadlock 5xx, knee rule (earliest step).
Defects found and fixed in own files: stub accepted one password only (approver login); P5 test assertion on non-GET login POST.
NOT VERIFIED: any real-API or reference-hardware run; local smoke via `scripts/perf/run-baseline.sh` (needs an isolated cluster/namespace); server-side growth; response shapes of party/item PUT; all thresholds are proposals.
