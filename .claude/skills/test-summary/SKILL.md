---
name: test-summary
description: Summarize dotnet .trx, vitest json and Playwright json result files in a few lines instead of reading full test logs.
---

After a test run, do not read the full log. Start from a clean output directory and take `start=$(date +%s)` just before the command; run it with `set -o pipefail`, `tee` the full log, capture the exit code `rc`, then run `node scripts/ops/test-summary.js --text --command-exit $rc --started-at $start <result-file>` (a stale result file is refused). The result file alone never proves a pass: PASS (exit 0) needs `--command-exit 0` AND all parsed tests green; without `--command-exit` the verdict is UNVERIFIED (exit 2); failures give exit 1 (names and first error line, untrusted text); exit 2 also means missing, truncated or malformed input: then read the full log. Details: docs/TEST-OUTPUT-SUMMARY.md.
