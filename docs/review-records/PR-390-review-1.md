# PR 390 review 1 (UI remediation slice 5: F-010, F-011, F-032, F-033)
- Head reviewed: bf0412a9a6853d288f80021afbac554161a4dc7d (full diff, 11 files). Reviewer: independent Opus-family subagent (not the author). Prompt: read-only full-diff review of Tabs overflow cue (listeners, RTL scrollLeft, keyboard/ARIA, no input reset), CSS scoping, FinancialStatements request-sequence guard, Journal chip/dash, isolatedRange, pinned journalGrid test edits, AR/EN parity, Web/Tauri parity; ran checks and opened screenshots.
- Checks: typecheck; vitest web 1815 / ui 225 / api-client 107; build; check-qa; e2e mobile-slice5+smoke 17/17 and full e2e 187/187; screenshots ar/en 1366, 320/390 wide fonts, tabs wrap/cue inspected.
- Verdict: CHANGES REQUESTED. No Critical/High.
- M-1 (Medium): fade painted with --color-card over page background (white rectangle, dark mode too). M-2 (Medium): scrollIntoView scrolled the page (72px at 1366x120 on mount).
- L-1 superseded 401 not passed to auth handler; L-2 export error under new tab; L-3 ResizeObserver deps; L-4 identical draft/cancelled chips (cosmetic).
