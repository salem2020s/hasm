# PR 388 review 1 (number-formatting slice 2, D-343)
- Head reviewed: dd09b08e4cf3af55802f3ebdfe8691610b09d284 (full diff, 16 files). Reviewer: independent Opus-family subagent (not the author). Prompt: read-only full-diff review of exact-decimal helpers, float arithmetic in previews, policy fit (Q-4 extension to stock values), guard allow-list, changed test expectations, RTL isolation, e2e-qa screen, D-343 placement.
- Checks: typecheck clean; full web vitest 90 files/1810 passed; helper probes exact (signs, zeros, huge, small, invalid input).
- Verdict: approve after M1. No Critical/High.
- M1 (Medium): stock values/GL reconciliation figures use Unit cost class (2-decimal minimum) but policy doc said Money — fix by recording a limitation (Q-6). L1 base quantity format differs before/after save; L2 sumDecimalText silently ignores invalid entries; L3 weak assertion "60"; L4 orphaned JSDoc.
