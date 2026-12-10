# Performance baseline (PKG-PERF-00, backlog D-1, audit findings F-181, F-182, F-184)

Status: first recorded baseline, one run on one shared development machine. **Measurement only**: no threshold, no pass/fail rule and no CI gate is defined here (any threshold is an owner decision, OD-PERF-1 / OD-PERF-2 in `docs/ROADMAP-BACKLOG-2026-12-08.md`). No migration, no index, no production code and no workflow was changed. Every number below is the reading of one run; treat it as an order of magnitude, not as acceptance evidence.

## What is recorded

| Read path | Scenario id (tool) | What it calls |
|---|---|---|
| Trial balance | `ledger_trial_balance` | `GET /api/v1/company/reports/trial-balance`, whole fiscal year |
| General ledger | `ledger_general_ledger_100` | `GET .../reports/general-ledger`, one account (rotating), 100 rows |
| Journal posting | `save_post_journal` (mixed `run`) | create, submit and post one journal entry (three requests, one sample) |
| Stock balances | `stock_balances_paged` (new) | `GET .../stock-balances`, first page of 50 |
| Paged lists and lookups | `list_*`, `lookup_*` | journal, stock documents, items, parties; by-id reads; the F-180 full-collection read |
| Item / party search | `item_search`, `party_search`, `customer_search` (mixed `run`) | the `search` parameter of the item and party lists (F-184 leading-wildcard pattern as the UI uses it) |

## Method (reproducible)

```
HASM_PERF_PROFILE=baseline scripts/perf/run-baseline.sh      # profiles: smoke (mechanics, about 1 minute), baseline (this document), large (the 20,000 / 10,000 / 20,000 / 5,000 counts of the README)
```

`scripts/perf/run-baseline.sh` (root, Linux, PostgreSQL 16 server binaries) builds `Hasm.Api` and `Hasm.Admin` in Release, creates a fresh disposable cluster with the unchanged `scripts/test-pg/new-test-cluster.sh` inside a private network namespace (it listens on `127.0.0.1:5433` only there; nothing connects to 5432; the unchanged capacity token and CPU gate of the isolated runners apply), then runs `tools/loadtest/baseline.js`:

1. Official `Hasm.Admin` tool: audit and encryption keys, system database, administrator, company registration and provisioning (least-privilege runtime role; the API holds no administrative credential).
2. Real `Hasm.Api` over loopback HTTP (Production environment).
3. Company set-up through the real API: profile, generic chart template (27 accounts), time zone, SAR base currency, fiscal year 2026 (monthly), one warehouse (the Trial entitlement refuses a second), inventory default valuation (moving average) and inventory accounting accounts, and two users with custom company-scope roles (maker; stock approver), so separation of duties applies.
4. `loadtest.js seed` (deterministic, seed `hasm-loadtest-1`, plan digest recorded in the seed manifest): items, parties (about 60% with a customer role), journal entries (create, submit, post), stock documents (create, submit, approve by a second user).
5. The approved receipts are posted (date order, one at a time; back-dated posting is refused by the product), so the stock balance read has rows. Posting also creates an automatic journal entry "Stock receipt <number>" per receipt.
6. `loadtest.js perf` (read-only; 10 warm-up and 100 timed iterations per scenario, single session, no concurrency) and `loadtest.js run` (the stage 1 weighted mix, concurrency 1, 1,000 iterations).

Timings are client-side wall-clock milliseconds per HTTP request (includes the Node client, loopback and the API), nearest-rank percentiles of successful samples. The results files (`perf.json`, `run.json`, `seed-manifest.json`, `environment.json`) are written to `loadtest-results/baseline-<time>/` (git-ignored) and are not committed.

A small change to the existing load-test tool was needed and is covered by tests: `perf` gained the scenario `stock_balances_paged`; the load-test company check (`tools/loadtest/lib/company.js`) now also accepts the automatic journal entry whose description is exactly `Stock receipt|issue <number>` (it exists only after stock documents are posted; items, parties and stock documents are still checked to be load-test data, and every other entry still refuses the company).

## Data volume (measured through the API at the start of `perf`)

| Kind | Count |
|---|---|
| Items | 5,000 |
| Parties | 2,000 (1,171 customer roles) |
| Journal entries, all posted | 3,300 (3,000 seeded plus 300 automatic stock-receipt entries) |
| Stock documents | 500 (300 receipts, all posted; the rest issues and transfers, approved only) |
| Accounts | 27; warehouses 1; companies 1 |
| Seeding time | 735 s (concurrency 4); posting the 300 receipts took 67 s |

This is well below the reference volumes of the load-test acceptance (20,000 items, 10,000 parties, 500,000 entries and stock movements): it is a small-company baseline, not a scale test. The `large` profile exists but was not run.

## Results (single run, milliseconds)

`perf` (100 samples each, 0 errors in every scenario):

| Scenario | min | p50 | p95 | max | rows in last response |
|---|---|---|---|---|---|
| ledger_trial_balance | 37.0 | 58.6 | 73.5 | 88.4 | 38 |
| ledger_general_ledger_100 | 29.4 | 38.8 | 60.2 | 69.4 | 100 |
| stock_balances_paged | 33.0 | 40.6 | 54.2 | 58.3 | 50 |
| list_journal_paged | 32.1 | 38.9 | 46.8 | 50.5 | 50 |
| list_stock_docs_paged | 25.2 | 32.7 | 42.6 | 56.9 | 50 |
| list_items_paged | 26.5 | 31.9 | 37.7 | 47.0 | 50 |
| list_parties_paged | 26.2 | 32.9 | 44.0 | 65.4 | 50 |
| lookup_journal_by_id | 27.7 | 32.4 | 42.0 | 48.6 | 1 |
| lookup_stock_doc_by_id | 25.4 | 30.5 | 35.7 | 41.1 | 1 |
| lookup_item_by_id | 24.9 | 29.6 | 40.6 | 66.7 | 1 |
| lookup_party_by_id | 26.0 | 32.9 | 48.8 | 60.0 | 1 |
| lookup_item_via_full_collection (F-180 pattern, server default page) | 23.7 | 45.4 | 61.2 | 83.8 | 50 |

`run` (stage 1 mixed scenarios, concurrency 1; the tool's own verdict is `NOT VERIFIED` and is not evidence):

| Scenario | samples | min | p50 | p95 | max |
|---|---|---|---|---|---|
| item_search | 307 | 28.9 | 47.3 | 66.1 | 84.7 |
| party_search | 152 | 26.2 | 42.7 | 61.5 | 79.7 |
| customer_search | 159 | 31.1 | 54.0 | 75.7 | 82.7 |
| screen_load (7 calls in parallel) | 1,253 | 61.6 | 112.3 | 164.7 | 242.7 |
| save_post_journal (create + submit + post) | 109 | 153.0 | 225.0 | 283.9 | 322.3 |
| report_trial_balance | 46 | 35.1 | 50.8 | 71.7 | 78.0 |
| report_general_ledger | 48 | 33.4 | 49.5 | 67.7 | 83.3 |
| invoice_save_post, stock_balance_report (of `run`) | 0 | not implemented in `run`; the stock balance read is measured by `perf` above | | | |

## Reading the numbers against the findings (what this does and does not show)

* **Floor.** The cheapest authenticated reads (by-id lookups) sit at about 30 ms p50, so roughly that much of every figure is per-request cost (client, loopback, session and authorization), not the query.
* **F-182 (ledger report rescans the posted ledger per page; `count(*) OVER()`).** At 3,300 posted entries the trial balance is about 59 ms p50 and one account's general ledger page about 39 ms p50, only 10 to 30 ms above the floor. At this volume the suspected rescan is **not visible**; the finding concerns growth, and this run cannot confirm or refute it at 100,000 or more entries. The `large` profile (20,000 journals) is the next step; a run at 500,000 entries needs a dedicated reference machine and a faster seeding method.
* **F-184 (leading-wildcard `ILIKE` without an index).** Item search over 5,000 items (p50 47 ms, p95 66 ms) and party search over 2,000 parties are within about 20 ms of the floor: the sequential scan is cheap at this size. Not measured at 20,000 items or more.
* **F-181 (import apply holds the audit-stream lock for up to 50,000 rows).** **NOT MEASURED.** The harness has no import scenario (an import needs the second-factor-enrolled approver, the encrypted import store and the offline approver grant, as in the E2E suite). The lock-hold time remains an open measurement task.
* **Journal posting** is the heaviest measured write: about 225 ms p50 for the three-request chain (about 75 ms per request) under a single sequential client. Concurrency, lock contention between simultaneous posters and the audit-stream lock are **not** measured here (`run` concurrency 1; seeding used 4 workers but its time is not a per-request latency).
* **Stock balances** read the 300 posted receipts' positions (page of 50); stock balance reads after issues, transfers or a long history are not measured (issues were approved but not posted).

## Machine caveats

* One 4-vCPU, 16 GB Intel Xeon (2.10 GHz) virtual machine, Linux 6.18, PostgreSQL 16.15 in a default-configured disposable cluster (no tuning), .NET 10 Release build, Node 22. The API, PostgreSQL, the load generator and the seeding all ran on the same machine.
* **The machine was shared with other development work.** The 1-minute load average rose from 3.0 at the start to 14.7 at the end of the run (4 CPUs), so contention almost certainly inflated and blurred the timings; a quiet dedicated machine will be faster and steadier. It is recorded in `environment.json` for every run.
* One run, no repetition, so no run-to-run variance is known; do not compare two numbers closer than the spread between min and p95 shown above. Percentiles of 100 samples (p95 is the 95th of 100) are coarse.
* The Trial entitlement limits the company to one warehouse; the company has one branch and one currency. Single session, loopback HTTP, no TLS, no browser: this is API latency, not user-perceived screen time.
* Commit measured: `39bc4d96` plus the tooling of this change.

## Repeating it

`HASM_PERF_PROFILE=smoke scripts/perf/run-baseline.sh` proves the mechanics in about a minute. `HASM_PERF_PROFILE=large` uses the README's large counts (seeding takes hours); `HASM_PERF_OUT=<dir>` chooses where results go. When a future change claims a performance improvement, run the same profile on a quiet machine before and after and compare p50 and p95 with the load average recorded; do not add thresholds to CI without the owner's OD-PERF decision.
