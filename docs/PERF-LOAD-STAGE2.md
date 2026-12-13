# Load harness, stage 2 (Phase 5.1, LW-47): soak mode, more read scenarios, statistics and report

Status 2026-12-13. Tooling and offline tests only. **Nothing in this document was run against a real server.** The evidence is the node test suite against an in-process stub HTTP server on loopback (`tools/loadtest/tests/soak.test.js`). The 60-minute run and every performance conclusion are **NOT VERIFIED**. **No threshold is applied (OD-PERF)**: the harness records measurements and never decides pass or fail; thresholds are an owner decision.

Stage 1 (`plan`, `seed`, `run`, `perf`) is unchanged and documented in `tools/loadtest/README.md`, `docs/DEVELOPMENT.md` and `docs/PERF-BASELINE.md`. Stage 2 adds a separate command, `tools/loadtest/soak.js`, and reuses the stage 1 guard, client, company check, seeded PRNG and scenario registry.

## What was added

| Part | File |
|---|---|
| Soak runner (virtual users, ramp-up, think time, graceful stop, plan digest) | `tools/loadtest/lib/soak.js` |
| Statistics (percentiles, status accounting, throughput buckets) | `tools/loadtest/lib/soakstats.js` |
| Report generator (JSON plus markdown) | `tools/loadtest/lib/soakreport.js` |
| Command line | `tools/loadtest/soak.js` |
| Five read scenarios added to the stage 1 registry (`lib/perf.js`, routes in `lib/endpoints.js`); marked `stage2`, so the stage 1 `perf` command runs them only when named in `--only` (its default set and therefore stage 1 results before and after are unchanged) | see below |
| Tests (stub server, no PostgreSQL, no real API) | `tools/loadtest/tests/soak.test.js` |

### Added read scenarios (all `GET`, verified in the endpoint sources)

| Scenario id | Request | Permission needed by the load user |
|---|---|---|
| `cheque_register_paged` | `GET /api/v1/company/cheques?limit=50&offset=0` | `company.cheques.view` (branch-scoped) |
| `cheque_due_soon` | `GET /api/v1/company/cheques/due-soon?asOf=<year>-06-30&days=30&limit=50&offset=0` | `company.cheques.view` |
| `receivables_open_items` | `GET /api/v1/company/receivables/open-items?kind=receivable&limit=50&offset=0` | `company.receivables.view` (branch-scoped) |
| `receivables_ageing` | `GET /api/v1/company/receivables/ageing?kind=receivable&asOf=<year>-12-31` | `company.receivables.view` |
| `stock_movement_report` | `GET /api/v1/company/stock-balances/movement?from=<year>-01-01&to=<year>-12-31&limit=50&offset=0` | `company.stockbalance.view` (warehouse-scoped) |

Verified in code: the cheque and receivables endpoints answer `400 invalid_request` for any query parameter not in their allow-list, so only listed names are sent (a test compares the scenario parameters with the `ListParams`, `DueParams`, `ItemParams` and `AgeingParams` arrays in the source); the movement report requires `from` and `to` and caps `limit` at 200. In the production build no receivable or payable document type is registered yet (`NoReceivableDocumentTypes`), so the two receivables reads answer empty results: they measure routing, authorization and the empty path, not data volume; the register of cheques needs seeded cheques, which the harness does not create (it never writes), so on a seed-only company that read is also empty. A user without the permission gets an empty or refused answer, which the report counts as refusals, not as latency.

Scenarios not added on purpose: the cheque and receivables detail reads (need ids the harness cannot create), the stock ledger (needs an item and a warehouse id pair), and anything that writes or exports.

## Running it on a reference environment

### Prerequisites
* The installed backend and PostgreSQL on the reference machine described in the repository docs (see "Reference profile" below), with the company seeded by the stage 1 `seed` command (journal, stock documents, items, parties; `docs/DEVELOPMENT.md`, "Load-test harness"). The company must contain only load-test data (the stage 1 company check runs before the first measured request and refuses anything else).
* `HASM_LOADTEST_DISPOSABLE=this-installation-is-disposable` (the stage 1 acknowledgement), never port 5432, https for a non-loopback API, and optionally `--environment <file>` (declared reference facts; stage 1 format).
* Credentials only from the environment: `HASM_LT_LOGIN`, `HASM_LT_PASSWORD`. Every virtual user signs in separately with them, so use a dedicated load-test user holding the three view permissions above. Never put credentials in files, scripts or the command line.
* Node 20 or later on the load generator. Run the generator on a different machine than the server when the goal is to measure the server (the harness records the generator's own CPU and RAM; a saturated generator invalidates the numbers).

### Commands
```
# short mechanics check (about a minute)
node tools/loadtest/soak.js --api https://HOST:PORT --company <id> --duration-seconds 60 --vus 4 --warmup-seconds 10

# the documented soak: 60 minutes (the default duration), 50 sessions as in the reference profile
node tools/loadtest/soak.js --api https://HOST:PORT --company <id> --vus 50 --ramp-up-seconds 120 --warmup-seconds 300 \
     --think-ms 1000 --think-dist exponential --seed hasm-loadtest-1 --out-dir loadtest-results
```
Options: `--duration-seconds` (default 3600, hard maximum 14400), `--vus` (1 to 200, default 4), `--ramp-up-seconds` (virtual user k starts at ramp-up x k / N), `--warmup-seconds` (requests whose intended start is earlier are excluded from every figure), `--think-ms` (mean think time, minimum 1, default 500; 0 is refused because the intended schedule would never advance) and `--think-dist fixed|uniform|exponential`, `--only a,b` (scenario ids), `--seed`, `--year`, `--progress-seconds` (an interim summary line on stderr), `--bucket-seconds` (throughput bucket, default 60), `--out-dir` (default `loadtest-results`, git-ignored). Unknown or out-of-range values are refused with exit code 2 before any request; a refused target exits with 3.

`SIGINT` (Ctrl+C) and `SIGTERM` stop gracefully: no new request starts, requests in flight finish, and the report is still written with the line `NOT VERIFIED: the run stopped early (signal)`.

### Reference profile (as stated in the repository docs only)
`docs/RELEASE1-ACCEPTANCE.md` (D-038), mirrored by `REFERENCE` in `tools/loadtest/lib/results.js` and by SRS 18: 8 vCPU, 32 GB RAM, 500 GB SSD, backend and PostgreSQL together, 5 companies, 50 concurrent sessions; 20,000 items, 10,000 customers and suppliers, 100,000 invoices, 500,000 entries and stock movements; a sustained load of 3,600 seconds; P95 targets of 1,000 ms (search), 2,000 ms (screen), 3,000 ms (save and post), 5,000 ms (report). The stage 2 soak maps to the sustained load (`--duration-seconds 3600`) and the 50 sessions (`--vus 50`). It reads only, so the save and post target is out of its scope, and it does not create invoices, so the 100,000-invoice volume is not reachable with the existing seed command (stage 1 limitation, unchanged). The stage 2 report **does not compare anything to these targets**; the stage 1 `run` command keeps its own comparison and its NOT VERIFIED rule.

## Method and limits of the statistics
* **Percentiles**: P50, P90, P95, P99 and max per scenario and overall, nearest-rank over successful (2xx) requests that started after the warm-up. No interpolation, no estimation. Few samples give coarse percentiles (P99 of 100 samples is the largest value).
* **Status accounting**: every request is counted by HTTP status; status 0 means network failure or timeout. 401, 403 and 429 are counted as **refused** (the server's guards answered), everything else outside 2xx as **errors**. Failed requests never enter the percentiles.
* **Throughput**: completed requests per time bucket (completion time), with ok and not-ok counts and requests per second.
* **Coordinated-omission-safe timing**: each virtual user follows a schedule of INTENDED start times (previous intended start plus a think time drawn from the seeded PRNG), not "when the last response arrived". Two numbers are kept: `service` (send to last byte) and `corrected` (intended start to last byte, never smaller than service). A server stall therefore shows in the corrected percentiles of the requests that were due during it. **Limits**: a virtual user is closed-loop (never two requests in flight), so a stall still lowers the offered load; the corrected figure charges the lost schedule to later requests but is not an open-loop (constant arrival rate) measurement. The plan is an open-loop schedule of one request per think time and virtual user: when the mean think time is below the service time the schedule runs ahead of the server, corrected latency grows with run time (the correction is unbounded) and the corrected percentiles describe the backlog, not the server. The report then carries an explicit `warnings` entry (JSON) and a "Warnings" section (markdown) whenever the configured mean think time is below the median service time; choose a think time well above the service time. Percentiles are computed from one sorted copy and never through an argument spread, so a run of any length up to the 5 000 000-sample cap produces its report (an earlier draft threw above about 125 000 samples). Timer jitter of a millisecond or so on the generator is not removed. Client-side timeouts (30 s) count as status 0.
* **Determinism**: the choice of scenario and the think time of (seed, virtual user, iteration) depend on those three values only; the plan digest (sha256) covers the options and the first 64 draws of every virtual user, so two runs with the same seed and options have the same digest. The measured times of course differ between runs.
* **Memory bound**: at most 5,000,000 samples are kept; reaching it stops the run with the reason `sample_cap` (recorded in the report).

## What the report contains
`soak-<time>.json` (schema `hasm-loadtest-soak/1`) and `soak-<time>.md`: host CPU count, model and RAM, Node version, commit, seed, plan digest, the measured data profile, the configuration, the stop reason and elapsed time, per-scenario counts (requests, ok, refused, errors, by status) and percentiles (service and corrected), throughput buckets, the lines `NOT VERIFIED: ...` and `No threshold applied (OD-PERF)`, and `verdict: null`. The generator is deterministic: identical inputs give identical bytes (the clock and host facts are inputs). The report contains no credentials, tokens or response bodies (tested with canaries).

The `NOT VERIFIED` lines always include the 60-minute soak when the planned duration is shorter, any scenario that did not run, any early stop, "any write path" and "any SRS 18 target". A report is a record of what was measured on that machine at that time; it is not acceptance evidence by itself.

## What is NOT done
* The 60-minute run itself, on any machine (NOT VERIFIED). The tests ran seconds against a stub.
* Any pass/fail verdict or threshold (owner decision OD-PERF).
* A reference-environment run: no 8 vCPU / 32 GB machine, no 20,000-item company, no 50 concurrent sessions were available to this work.
* Load on write paths (create, submit, post): out of scope for the soak; stage 1 `run` covers its own scenarios.
* Server-side resource sampling (CPU, memory, PostgreSQL statistics) during the run: the operator records those separately (not automated).
* An open-loop (constant arrival rate) mode.
* CI wiring: the new tests run with `node --test tools/loadtest/tests/soak.test.js`; they are not part of `smoke.test.js` (that file is unchanged) and a `.github` change is outside this package, so Cloud decides whether to add the file to the existing CI step.

## Tests
`node --test tools/loadtest/tests/soak.test.js` (20 tests: argument bounds and the 4-hour hard maximum, plan digest, think-time distributions, statistics and warm-up exclusion, stub-server soak with independent sessions and GET-only traffic, deterministic request sequence, coordinated omission, graceful stop, error/refusal/timeout accounting, fail-closed session setup, sample cap, scenario parameters against the backend allow-lists, report content and determinism, command-line refusals, source scan for write verbs, statistics over 300 000 samples, the think-time minimum and warning, stage 2 scenarios opt-in for stage 1). Run every loadtest test file with the glob `node --test tools/loadtest/tests/*.test.js`; the directory form `node --test tools/loadtest/tests/` does not resolve on Node 22. Stage 1: `node --test tools/loadtest/tests/smoke.test.js` (18 tests, unchanged and green).
