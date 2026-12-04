---
name: test-summary
description: Summarize dotnet .trx, vitest json and Playwright json result files in a few lines instead of reading full test logs.
---

After a test run, do not read the full log. Write results to a file (and `tee` the full log), then run `node scripts/ops/test-summary.js --text <result-file>`. Exit 0 pass, 1 failures (names and first error line printed), 2 input missing/truncated/malformed or zero tests: then read the full log. Formats and commands: docs/TEST-OUTPUT-SUMMARY.md.
