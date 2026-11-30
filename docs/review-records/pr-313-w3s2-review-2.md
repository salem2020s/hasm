# Independent review record (delta re-review)

* **Pull request:** #313 (branch `feature/w3-s2-learning-panel`, W3-S2 Learning panel)
* **Head SHA reviewed (full 40 characters):** ca9afbd03bb8162d252b3aa024fb437baa9fa553 (base `origin/main` 50919c3ce8a7c4bab1b7b4fdb7d6fb37e916d31d; previous review on 375f988a39c25b36ff070900c559a5a0fabf4d8f)
* **Reviewer context:** separate agent (independent reviewer, not the author's context); model family Claude Opus. Prompt summary: "Independent delta re-review of PR 313 at ca9afbd0: verify M1, M2, L1-L5 of the 375f988a review are genuinely fixed, no test weakened, e2e meaningful (AR/EN round trip preserving typed input, route following), D-286 coherent and decision ids unique, ROADMAP generation consistent; review delta 375f988a..head and the full diff origin/main...head; run learning-panel unit tests and typecheck in a temporary worktree; do not edit the branch."
* **Scope read:** delta `git diff 375f988a..ca9afbd0` (the Numbering.tsx change and pr-312 record come from the merge of main, PR 312, not authored here) and full diff `origin/main...ca9afbd0` (11 files, +377: App.tsx, app.css, LearningMode.tsx, LearningPanel.tsx, learningPanel.test.tsx, messages.learning.ts, messages.ts, e2e/learning-panel.spec.ts, DECISIONS.md, ROADMAP.md, tools/roadmap/workspace.md). Context: learning/index.ts (getAssistance/ASSISTANCE), packages/ui tokens.css, playwright.config.ts, previous review record.
* **Checks run (commands and results)** (detached worktree at ca9afbd0, `npm ci` in `src/frontend`, removed afterwards):
  - `node tools/roadmap/generate.js --check`: CHECK OK (127 total, 42 phases).
  - `npx vitest run src/learningPanel.test.tsx src/mobileFormsCss.test.ts` (apps/web): 2 files, 14 tests passed (same count as at 375f988a; one test replaced by a stronger one, none removed).
  - `npx tsc --noEmit -p .` (apps/web): exit 0.
  - `E2E_CHANNEL=chrome npx playwright test e2e/learning-panel.spec.ts e2e/workspace-regions.spec.ts` (production build + vite preview, local Google Chrome since the Playwright chromium download is blocked by the proxy): 3 passed, including the new learning-panel spec.
  - DECISIONS.md decision ids: no duplicate `| D-n |` rows (269 rows); D-286 is new and unique (D-281 absent on main as well, not introduced here).
* **Findings (verification of earlier findings):**
  - M1 FIXED: D-286 records the interim header toggle with context, alternatives (a)-(c), rationale, in-memory visibility (preference store pending owner P1) and the W1-S2 follow-up; the follow-up is mirrored in tools/roadmap/workspace.md and the generated ROADMAP.md (generator check OK). Text coherent with D-285 and the plan.
  - M2 FIXED: `e2e/learning-panel.spec.ts` runs in the real production CSS/layout (picked up by `npx playwright test` in frontend.yml and linux-verification.yml): toggle closed -> open on journal page with content, inline-end placement in LTR, route following journal -> chart of accounts -> currencies (empty state) with toggle still pressed, back to journal, typed debit "125.5", EN -> AR switch (html and panel dir rtl, Arabic content, region mirrored, value preserved), AR -> EN (value preserved), close via region close button. Route following happens before typing; justified in the spec (the unsaved-changes guard correctly blocks leaving a dirty editor). Meaningful, not a smoke stub.
  - L1 FIXED: "unavailable" only for a page that has a registered ASSISTANCE entry whose availability is not "available"; a page without an entry shows "no content yet".
  - L2 FIXED: `group()` splits on "." and groups only the integer part.
  - L3 FIXED: `aria-controls` set only while the region is visible.
  - L4 FIXED: undefined `--color-surface-alt` replaced by the defined token `--color-info-soft`; trailing blank line removed.
  - L5 FIXED: the vitest test now types into the journal debit field on a page with content, opens the panel (content rendered), switches language (panel dir ltr) and closes, asserting the value is kept.
* **New findings:**
  - **Low N1:** `.learning-empty, .learning-note { color: inherit; }` replaced `var(--color-text-muted, inherit)` although `--color-text-muted` IS defined (tokens.css #4b5563); the rule is now a no-op and the empty-state/currency note lose their muted styling. Not a defect (contrast only improves); either restore `var(--color-text-muted)` or delete the rule. Follow-up: next touch of the Learning panel CSS.
  - **Low N2 (cosmetic):** double blank line after `debit.fill("125.5")` in the e2e spec.
  - No Critical, High or Medium. No test weakened or removed; no test count reduced; no protected file touched (no `tools/verify/**`, workflows, required-checks, CODEOWNERS, CLAUDE.md).
* **Blocker or High findings open:** none.
* **NOT VERIFIED:** hosted GitHub Actions on ca9afbd0 (at review time e2e-smoke, frontend-build-test, desktop-build, e2e-fullstack, picomatch jobs in progress; docs-traceability, ci-guard, guard-selftest, dependency-scan, secret-scan success); the merge gate must use `verify-head.js --expect-sha ca9afbd03bb8162d252b3aa024fb437baa9fa553`; Tauri build (no Tauri-specific code); full apps/web vitest suite not re-run in this delta (targeted files only); screen-reader behaviour.
* **Verdict:** approve (M1, M2, L1-L5 genuinely fixed; only two new Lows, recorded with follow-up), subject to green exact-head CI.
