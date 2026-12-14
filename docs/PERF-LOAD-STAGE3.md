# Load-test harness, stage 3 (write mix, mixed workload, contention, step load, bulk seeding)

Status: tooling only (LW-M12 / M-C). **Nothing here is a performance result.** Every threshold is a PROPOSAL (OD-PERF, owner decision); the harness records and never judges (`verdict: null`). No run on reference hardware has been made: every performance statement is NOT VERIFIED.

Stage 1 and 2 are unchanged: see `docs/PERF-LOAD-STAGE2.md` and `tools/loadtest/README.md`. The plan this implements is `docs/evidence/lw-m3/5.1-stage3-plan.md`.

## Safety rules (same as stage 1 and 2, enforced before the first measured request)
- `HASM_LOADTEST_DISPOSABLE` acknowledgement required; loopback only unless https with an environment file; never port 5432 (`lib/guard.js`).
- The company must be a load-test company (`assertLoadTestOnly`: only `LT-I-`, `LT-P-`, `LT entry`, `LT-S-` style data).
- Writes go ONLY through the real API (never SQL), so triggers and invariants stay exercised.
- Credentials only from `HASM_LT_LOGIN` / `HASM_LT_PASSWORD`; the second user (stock approval, separation of duties) from `HASM_LT_APPROVER_LOGIN` / `HASM_LT_APPROVER_PASSWORD`. No secret in files, arguments or reports (canary tests).

## Usage
`node tools/loadtest/stage3.js <command> --api <url> --company <id> [options]` (exit 3 on a refused target, 2 on bad options).

| command | what it does |
|---|---|
| `volumes` | measures items, parties, journal entries, stock documents through the API (invoices: reported not readable); optional `--planned-*` for the 2% deviation flag |
| `invariants` | trial balance debits equal credits (exact decimals, 4 places), numbering contiguity and duplicates |
| `writes` | W1 journal create/submit/post, W2 stock receipt/issue (needs approver), W4 party/item create and update; sampled read-back of each effect; W3, W5 reported `implemented:false` |
| `mixed` | read/write/report ratio (default 70/25/5 PROPOSED, `--ratio`), 50 sessions, ramp, warm-up, exponential think time, per-class corrected P95, end invariants |
| `contention` | C1 same-document race, C2 numbering burst, C4 hot account; C3 reported not implemented; deadline bounded |
| `step` | E1: one mixed run per step (`--steps 10,25,50,75,100,150`, `--step-seconds 600`); the knee is the first step whose class P95 exceeds its PROPOSED target (`--target-search|screen|save|report` ms) |
| `endurance` | E2: one long mixed run (default 3600 s, hard maximum 4 h), P95 per class in equal windows (`--windows`) |
| `growth` | E3: screens and reports only at the CURRENT volume; the report carries the MEASURED volumes and `--level` label |
| `bulkseed` | resumable seeding through the API to target totals (`--items --parties --journals --stock-docs`, `--concurrency`, `--overlap`, `--max-errors`, `--dry-run`) |
| `marker` | records a timestamp for an operator action (`--kind O1` backup, `O2` restart, `O3` audit verification, `--note`); performs nothing |

Common mixed options come from the soak engine (`--duration-seconds`, `--vus`, `--think-ms`, `--ramp-up-seconds`, `--warmup-seconds`, `--seed`, ...). Reports: JSON (`hasm-loadtest-stage3/1`) plus markdown.

## Statistics method
Nearest-rank percentiles over 2xx operations after warm-up (`lib/soakstats.js`). Coordinated-omission-safe: the intended start of each operation is scheduled from the plan (previous intended start + think time) and the corrected latency is measured from it; a virtual user is closed-loop. Client-side timings only: lock waits and server memory are not observed.

## Bulk seeding: how it resumes, what it cannot do
Records present are measured first (`LT-I-<n>`, `LT-P-<n>`, `LT entry <n>`, `LT-S-<n>`); only the missing indices are created, with the same deterministic plan and codes as `lib/seed.js`. An overlap window re-checks the last records before the resume point (a half-driven journal or stock document is advanced from its current state). After a transient failure the record is looked up before it is created again. Failures are counted with their index; more than `--max-errors` stops the run.
It CANNOT seed invoices (100,000 invoices need commercial documents; no production route exists, D-214 closed). Stage 1 `seed` remains the way to seed a small set.
**Snapshot-restore note (operator):** for repeatable volume levels (S0..S3) seed once, stop the API, take a database snapshot of the disposable cluster at each level (file-level copy of the stopped cluster or `pg_dump`), and restore it before each measurement run. The harness neither takes nor restores snapshots.

## Run validity flags (reported, not a verdict)
Generator CPU above 70%, measured volume versus planned more than 2% apart, early stop (`NOT VERIFIED: stopped early`), violated invariants.

## NOT VERIFIED (all of it, until a reference-hardware run exists)
- Every performance figure and the knee (no reference run); targets and ratios are proposals.
- Real response shapes of party/item PUT (the in-process stub mirrors the harness registry, not the server).
- Server-side memory, connection and bloat growth during endurance.
- Operator overlays O1 backup, O2 restart, O3 audit verification (no API; markers only); O4 attachments (needs phase 3.12); C3 recurring claim race (3.21 unwired); W3/W5 (no commercial-document route; the inbox is read-only).

## Tests
`node --test tools/loadtest/tests/stage3-foundation.test.js tools/loadtest/tests/stage3-writes.test.js tools/loadtest/tests/stage3-mixed.test.js tools/loadtest/tests/stage3-contention.test.js tools/loadtest/tests/stage3-step.test.js tools/loadtest/tests/stage3-bulkseed.test.js` (49 tests, in-process stub, no network). Each invariant checker has a mutation test.
