# Test output summarizer (test-summary)

`node scripts/ops/test-summary.js [--format trx|vitest|playwright] [--text] [--max-failures n] <result-file>...` prints a compact summary (totals, failed test names with the first error line, duration, and `sha256`/`bytes` of each input) so a session reads a few hundred bytes instead of a multi-megabyte log. It only READS the files named on the command line; full logs stay untouched and remain the evidence. It is developer tooling, not a CI gate, and nothing is wired into protected workflows.

Exit codes (fail closed): 0 all tests passed and at least one ran; 1 at least one test failed; 2 missing, empty, truncated, malformed or inconsistent input, unknown option, or zero tests (never "green" from nothing). With several files the worst code wins. Consistency checks: `.trx` needs `</TestRun>` and `<Counters total>` equal to the parsed results; vitest `numTotalTests` equals the parsed assertions; Playwright `stats` equals the parsed tests. Unknown outcomes or statuses exit 2. Playwright flaky tests (passed on retry) count as passed and are reported as `flaky`. Skipped, pending and not-executed tests are reported but are not failures.

Inputs: dotnet `.trx`; vitest `--reporter=json --outputFile=<file>`; Playwright `--reporter=json` (redirect stdout, or `PLAYWRIGHT_JSON_OUTPUT_NAME=<file>`). Plain line-reporter text is not supported (exit 2): use a json reporter.

## Keep the full log, summarize the file

```
dotnet test --logger "trx;LogFileName=$PWD/out/results.trx" 2>&1 | tee out/dotnet-full.log; node scripts/ops/test-summary.js --text out/results.trx
npx vitest run --reporter=json --outputFile=out/vitest.json 2>&1 | tee out/vitest-full.log; node scripts/ops/test-summary.js --text out/vitest.json
PLAYWRIGHT_JSON_OUTPUT_NAME=out/pw.json npx playwright test --reporter=json,line 2>&1 | tee out/pw-full.log; node scripts/ops/test-summary.js --text out/pw.json
```

Use the exit code of the TEST COMMAND for pass/fail of the run (use `set -o pipefail` with `tee`) and the summary for reading results; a summary that exits 2 means the result file cannot be trusted, so read the full log.

## Verification status

Tested with fixtures (including truncated, empty, malformed and failing cases) and VERIFIED against real output: three real `pg-integration.trx` files (about 7.6 MB, 2,428 tests, parsed in under 0.1 s, failures reported) and a real vitest json of `packages/api-client` (108 tests). Real Playwright json output was NOT available in the authoring environment: the Playwright parser follows the documented json reporter schema (`stats`, nested `suites[].specs[].tests[]` with `status`) and is UNVERIFIED against a real run; the first real use should be compared with the Playwright console totals.
