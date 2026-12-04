# Test output summarizer (test-summary)

`node scripts/ops/test-summary.js [--format trx|vitest|playwright] [--text] [--max-failures n] <result-file>...` prints a compact summary (totals, failed test names with the first error line, duration, and `sha256`/`bytes` of each input) so a session reads a few hundred bytes instead of a multi-megabyte log. It only READS the files named on the command line; full logs stay untouched and remain the evidence. It is developer tooling, not a CI gate, and nothing is wired into protected workflows.

**The result files alone can NOT prove a run passed.** A real vitest run that exits 1 because of an unhandled error writes json with `success: true` and every test passed; a crashed test host leaves a `.trx` with all recorded tests green. Therefore the exit code of the test command is a REQUIRED input: `--command-exit <code>`. Without it a green parse is `UNVERIFIED` (exit 2), never PASS.

Verdicts and exit codes (fail closed): `pass` (0) only with `--command-exit 0`, every parsed test green, no run-level error; `fail` (1) for any failed test, any run-level error (`.trx` ResultSummary outcome other than Completed/Passed, RunInfo error, aborted or crash text, vitest `success:false`, Playwright global errors) or a non-zero `--command-exit`; `invalid` (2) for missing, empty, truncated, malformed or inconsistent input, unknown options or outcomes, zero tests, the same file twice, nested `.trx` InnerResults, or a bad `--command-exit`; `unverified` (2) without `--command-exit`. Invalid input wins over failure. Consistency checks: `.trx` needs `</TestRun>`, `ResultSummary`, and EVERY `Counters` attribute equal to the parsed outcomes (`total`, `executed = total - notExecuted`, `passed`, `failed`, `error`, `timeout`, `aborted`, ...); vitest `numTotalTests` equals the parsed assertions; Playwright `stats` equals the parsed tests. Playwright flaky tests (passed on retry) count as passed and are reported as `flaky`. Skipped, pending and not-executed tests are not failures.

Untrusted text: test names, error lines and paths come from the test run. They are stripped of every control, escape (CSI, OSC) and bidi character, flattened to one line and clipped (200 characters) in both JSON and `--text`; the failures block is labelled untrusted. Read the verdict fields, never the names.

Inputs: dotnet `.trx`; vitest `--reporter=json --outputFile=<file>`; Playwright `--reporter=json` (redirect stdout, or `PLAYWRIGHT_JSON_OUTPUT_NAME=<file>`). Plain line-reporter text is not supported (exit 2): use a json reporter.

## Keep the full log, summarize the file

Always start from a CLEAN output directory, record the start time, run the command, keep its exit code, then summarize with all three: `--command-exit`, `--started-at` and the fresh result file. A stale result file from an earlier run plus a later command exit 0 must never pass: `--started-at <epoch seconds>` refuses any result file modified before the command started (1 s tolerance), and a clean directory removes the leftovers.

```
set -o pipefail; rm -rf out && mkdir out; start=$(date +%s)
dotnet test --logger "trx;LogFileName=$PWD/out/results.trx" 2>&1 | tee out/dotnet-full.log; rc=$?; node scripts/ops/test-summary.js --text --command-exit $rc --started-at $start out/results.trx
npx vitest run --reporter=json --outputFile=out/vitest.json 2>&1 | tee out/vitest-full.log; rc=$?; node scripts/ops/test-summary.js --text --command-exit $rc --started-at $start out/vitest.json
PLAYWRIGHT_JSON_OUTPUT_NAME=out/pw.json npx playwright test --reporter=json,line 2>&1 | tee out/pw-full.log; rc=$?; node scripts/ops/test-summary.js --text --command-exit $rc --started-at $start out/pw.json
```

(`$rc` right after the pipeline is the pipeline's status under `pipefail`; each command is shown as a separate example, take `start` just before the one you run.) Guards that exit 2: `--command-exit` or `--started-at` given twice (never "last wins"), the same file twice, two files with identical content (copy or hard link, they would be counted twice), a result file older than `--started-at`. `--started-at` is optional but expected: without it a stale file cannot be detected. A summary that exits 2 means the result file or the command exit is missing or cannot be trusted: read the full log.

## Verification status

Fixture tests (failing, green, truncated, empty, malformed, count mismatch, crashed `.trx` run, vitest success with a failing command, escape and forged-line names, worst-code ordering, duplicates) plus real data: real `pg-integration.trx` files (about 7.6 MB, 2,428 tests, parsed in about 0.1 s; every verdict agrees with the file's own ResultSummary and Counters), a real vitest json (`packages/api-client`, 108 tests), and real Playwright json (committed fixture `scripts/ops/tests/fixtures/playwright-real.json`; the independent review also ran a retries run with a flaky test and a `globalTimeout` run, and both were summarized correctly). NOT verified: a `.trx` from a real test-host crash (the crashed-run fixture is a mutated real file following the documented VSTest shape) and Playwright json from a browser-based run.
