# Independent review record

* **Pull request:** #428
* **Head SHA reviewed (full 40 characters):** 537f876f58a6073111aeb871a774a45924e9dff7
* **Reviewer context:** separate review agent (Claude Sonnet 5.5, same model family as the author), fresh context, isolated worktree; re-review of the full diff `origin/main...537f876f` after review 1 (M1 token split, M2 Settings render test); baseline: Codex Revision 3 package (read-only).
* **Scope read:** full diff against origin/main (14 files); every `--color-border-strong` / `--color-control-border` use in apps/web and packages/ui CSS; every remaining `var(--color-border)` border; contrastTokens.test.ts, pages.test.tsx addition; screenshots.
* **Checks run (commands and results):**
  * Ratios recomputed: #7f8c99 on card/surface/mint = 3.43/3.16/3.04; #b6c0c9 = 1.85/1.70/1.63.
  * CSS diff: `--color-border-strong` is back to #b6c0c9; the decorative uses (spinner track, chip-off, change-base, combobox list/empty, journal total rule, calc-float, tour popover, help menu, empty-state, report rules, add-company badge) are unchanged from origin/main. Control rules on the new token: `button`, `.field input/select`, `.field textarea`, `.add-company-btn` (+hover), `.calc-bar-btn[aria-disabled]:hover`, `.pv-search`. Pagination and DataTable controls are plain buttons/selects and inherit these rules. Checkboxes/radios are native; tabs have no boundary.
  * `npm ci`, typecheck: clean. `npm test`: api-client 107, ui 317, web 2073 passed. `npm run build`: OK. `node tools/verify/check-qa.js`: OK. `qa:screens` (isolated namespace, system chrome): 97 passed, 240 screenshots; opened ar 1366 journal validation, en 960 journal editor, en 1920 company settings: control outlines clear, journal total rule back at baseline weight, no layout shift. Full Playwright e2e (`E2E_CHANNEL=chrome`): 227 passed.
  * Mutations: control token set to #b6c0c9 -> contrastTokens fails; border-strong set to #7f8c99 -> fails; `.pv-search` moved to border-strong -> fails; `.tour-popover` moved to control token -> fails; isolation removed from Settings -> pages.test F-112 test fails. Reverted base `button` rule to border-strong -> NOT detected (see L1).
* **Findings:** no High or Medium; three Lows recorded.
  * L1 (Low): the selector-split test asserts only `>= 5` control-token lines in app.css, so reverting the base `button` or `.field input/select` rule to the light token passes. Follow-up: assert those selectors by name.
  * L2 (Low): `.pv-page` (preview page-number boxes, preview.css:26) keeps the light `--color-border`; preview-only, not a production control.
  * L3 (Low): the chart-of-accounts tree toggle glyphs (fixed ▾/▸) are not direction-aware; recorded follow-up from review 1.
  * Review 1 M1 and M2: fixed. Other review 1 checks (F-113, F-115, doc honesty, no backend/tools/.github/CLAUDE.md change) are unchanged and still hold.
* **Blocker or High findings open:** none
* **NOT VERIFIED:** CI status on the head SHA; screen-reader announcement of `role="img"`; each of the 240 screenshots (a representative set opened; no side-by-side run on current main).
* **Verdict:** approve
