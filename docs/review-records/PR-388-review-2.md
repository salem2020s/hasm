# PR 388 review 2
- Head reviewed: 9c67f001851ca0afc5b06b45f1e018af56a69756 (review 1 was dd09b08e). Same independent reviewer session (Opus family); full diff (16 files).
- Checks: typecheck clean; full web vitest 1810 passed; qa:screens "stock balances" 4 passed (ar/en, 1920x1080 and 1366x768), ar 1366 and en 1920 screenshots opened and inspected (grouping, real minus inside LTR isolate, zero, 20.222222 kept, no overlap); screenshots not committed.
- M1 (Q-6 recorded, wording, D-343), L1, L2 (returns null on invalid), L3, L4 verified FIXED; no regressions; guard ceiling 8 unchanged; CommercialDocuments untouched (Q-2a).
- N1 (Low): Q-6 precedes Q-4 in the doc (cosmetic ordering) — follow-up.
- Verdict: APPROVE. No Critical/High/Medium open. Not verified by reviewer: Tauri build, hosted CI exact head (lead gate).
