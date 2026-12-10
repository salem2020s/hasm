# HASM load-test harness (tools/loadtest)

Tooling only: no migration, no index, no production code. It talks to the real HTTP API as ordinary users. The authoritative description of stage 1
(`plan`, `seed`, `run`) is `docs/DEVELOPMENT.md`, section "Load-test harness". This file documents the PKG-PERF-00 measurement command `perf`
(backlog D-1, audit remediation PERF-00).

## perf: timed read scenarios (measurement only)

```
node tools/loadtest/loadtest.js perf --api https://127.0.0.1:PORT --company <id> --database-port 5433 \
     [--mode smoke|large] [--iterations N] [--warmup N] [--only id1,id2] [--year 2026] [--seed S] [--out FILE]
```

* Read-only: it never writes to the company. Seed first with `seed` (deterministic: `--seed`, default `hasm-loadtest-1`).
* Scenarios (single session, run one after another; each has `--warmup` discarded iterations, then `--iterations` timed ones):
  ledger (`ledger_trial_balance`, `ledger_general_ledger_100`), paged lists of 50 with rotating offsets (`list_journal_paged`, `list_stock_docs_paged`,
  `list_items_paged`, `list_parties_paged`) and single-record lookups (`lookup_journal_by_id`, `lookup_stock_doc_by_id`, `lookup_item_by_id`, `lookup_party_by_id`, and
  `lookup_item_via_full_collection`, which reads the item collection with no limit parameter, as a client does to find one record; the server answers its default page, so the row count is reported: the cost F-180 / D-2 would remove; compare it with `lookup_item_by_id`, the by-id read of the same record).
  A lookup scenario with no target record in the seeded company is reported as skipped, never omitted.
* Per scenario: samples, errors, min, p50, p95, max (milliseconds, nearest-rank percentiles of the successful samples) and the row count of the last
  response. Failed requests are counted as errors and excluded from the percentiles.
* The result file (`loadtest-results/perf-<time>.json`, git-ignored; or `--out`) records the seed value, the MEASURED seed size (items, parties,
  journal entries, stock documents, read through the API at start), mode, warm-up, iterations, host facts and the declared database port. Nothing else is written.
* **No assertion on absolute timings and no verdict.** Any pass/fail threshold is an owner decision (OD-PERF); the stage 1 `run` command keeps its own
  P95 targets and its NOT VERIFIED rule. Timings are indicative and specific to the machine and data they were taken on.

* `stock_balances_paged` reads the first page of 50 of `GET /stock-balances` (it needs posted stock documents to have rows; a seed alone only approves them).

### One-command baseline

`scripts/perf/run-baseline.sh` (`HASM_PERF_PROFILE=smoke|baseline|large`) creates the isolated cluster, API and company, seeds, posts the approved stock receipts, runs `perf` and `run`, and removes everything; `baseline.js` is its orchestrator. The recorded result, method and caveats are in `docs/PERF-BASELINE.md`.

### Modes

| mode | warm-up | iterations | seed to use (`seed` counts) | purpose |
|---|---|---|---|---|
| `smoke` (default) | 3 | 15 | `--items 200 --parties 100 --journals 60 --stock-docs 20` | mechanics and a first indicative number; seconds |
| `large` | 10 | 100 | `--items 20000 --parties 10000 --journals 20000 --stock-docs 5000` | the documented large run; seeding takes a long time (journals are created, submitted and posted one by one), run it on the dedicated reference machine |

`--iterations` (1 to 10000) and `--warmup` (0 to 1000) override a mode. Unknown modes, scenario ids and non-integer values are refused before any request.

### Safety (by construction)

`perf` refuses to start unless ALL hold, checked before the first request: `HASM_LOADTEST_DISPOSABLE=this-installation-is-disposable` is set; the API
address is loopback (`127.0.0.1`, `localhost`, `::1`; a remote address is refused even over https) and its port is not 5432; `--database-port 5433` is
given (the isolated test cluster); and `PGPORT` / `HASM_LOADTEST_DB_PORT`, when set, are 5433 too. The tool cannot see the cluster behind the API: the port
is the operator's declaration, so run it only against an installation whose database is the isolated cluster (`scripts/test-pg/`, e.g. inside the private
namespace of `scripts/test-pg/run-isolated.sh` / `scripts/e2e-fullstack/run.sh`). It also applies the stage 1 company check (a company holding data that
is not load-test data is refused). Credentials come only from the environment (`HASM_LT_LOGIN`, `HASM_LT_PASSWORD`; `HASM_LT_APPROVER_*` for `seed`
with stock documents). Never commit credentials, dumps or result files.

### Tests

`node --test tools/loadtest/tests/smoke.test.js` (no database, no real API). `tests/perf.test.js` (percentile maths, target refusal, argument validation,
the timing loop against a stub client, command-line refusals) is loaded by `smoke.test.js`, so the existing `backend-build-test` step runs it. That job's
path filter is `src/backend/**`, `tests/**` and the backend workflows: a change that touches only `tools/loadtest/` does not trigger it (it runs on every
push to `main`).
