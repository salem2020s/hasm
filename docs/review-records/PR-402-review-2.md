# PR 402 review 2
- Head reviewed: 51e49e08299e52d202675eda52791a0afc0a77a1 (fix commit on top of a merge of main/PR 400; 9 files). Same reviewer session (Opus family); full diff + delta.
- Checks: typecheck; web vitest 1857 + packages 107/234; build; check-qa; e2e smoke+mobile 137; qa:screens 44; screenshots inspected (ar 1366 negative/long-digit lines tab, ar 1920 list, en 1366 totals). Mutations: min/max, snapshot precedence, truncate, tax scale, configured minorUnits (now killed), editor gross and list gross with the pricing scale, line net with the tax scale, the F2 early-return bug (all killed); M7c (editor NET total with the pricing scale) survives.
- F1-F6 FIXED (F2 re-read against auth.handleError paths). N1 (Low): the editor NET total scale is not asserted (unit test's totalNet 20.12345 exceeds every scale; e2e does not assert Net) — follow-up: assert `1,250.5000 JOD` for Net in the qa spec or use a short totalNet.
- Not run: backend/PG (no backend change), Tauri build, full e2e beyond smoke+mobile, hosted CI.
- Verdict: APPROVE. No Critical/High/Medium open.
