# M-C / P6 results

`node --test tools/loadtest/tests/stage3-bulkseed.test.js` -> 9 tests, 9 passed, 0 failed, 0 skipped (first run).
Whole node set (perf, smoke, soak, stage3-* six files): 96 tests, 96 passed, 0 failed, 0 skipped.
Delivered: `bulkseed`, `marker`, `PERF-LOAD-STAGE3.md`, `CI-REQUEST.md`, `NEEDS.md`.
NOT VERIFIED: a seeding of real volume against a real API (only the in-process stub); the local smoke run of P1-P5 (`scripts/perf/run-baseline.sh`, needs an isolated cluster/namespace not available here).
