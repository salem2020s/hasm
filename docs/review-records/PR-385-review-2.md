# Independent review record (review 2) — PR 385

- Head reviewed: 90cb8c516daaffb5aca6db60156a717106ff9ecc (full diff vs origin/main, 12 files).
- Reviewer: separate Opus-family subagent (not author, not round-1 reviewer); read-only full-diff prompt covering exact-decimal correctness, expandExponent, clamping, guard strength, policy-doc consistency, RTL isolation, no invented accounting rules, no weakened tests.
- Checks run by reviewer: vitest numberPolicy/ledger/infoPanel (94 pass), typecheck clean, QA journal screens (ar/en) inspected, mutation tests (guard and property test fail as intended).
- Verdict: APPROVE. Critical/High/Medium: none. M1, M2, L1, L2, L4, L5, L6 verified fixed.
- N1 (Low) backlog "4 decimals everywhere" claim: FIXED. N2 (Low) Q-2a wording pending-not-decided: FIXED.
- N3 (Low) textual guard evadable by aliasing/Intl["NumberFormat"]: accepted; follow-up: optional total-occurrence cap.
- N4 (Low) no screenshot of the posted-entry balance line / info panel after L4 isolation: deferred to the slice-2 QA screenshot set (docs/VISUAL-LOCALIZATION-QA.md).
- Info: slice 3 must pass API values or addDecimal sums, never client float sums.
- Not verified by reviewer: full npm test, build, Tauri, hosted CI, mergeability (lead gate).
