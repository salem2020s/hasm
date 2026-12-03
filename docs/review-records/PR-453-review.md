# Independent review record

* **Pull request:** #453 (Revision 4 slice R4-6, tab strip hardening, branch `feature/r4-6-tab-strip`)
* **Head SHA reviewed (full 40 characters):** 6aca3ed86ee6a894a0aea4444d417f28975180d3 (confirmation review of the full diff; the initial review below was of 796ab43653fa5a8e8a73fd29448050c73a3d2140)
* **Reviewer context:** separate review agent (Claude Opus family, claude-opus-5-5), spawned by the lead with its own git worktree; it did not write the change and did not see the author's context. Prompt: "Independent full-diff review of PR 453 ... review `git diff origin/main...796ab436` in full; check the reveal callback (ResizeObserver loops, scroll jumps, RTL scrollLeft, manual-scroll fighting, roving tabindex, aria), CSS, non-vacuous tests (mutation), D-386 accuracy; re-run tests, typecheck, build, check-qa, e2e tabStrip spec; open and inspect AR and EN screenshots at 1366x768 and 960x600". Audit only: the reviewer changed no source file.
* **Scope read:** the FULL diff `git diff origin/main...796ab436` (merge base 82316de1 = origin/main at review time; 6 files: `docs/DECISIONS.md` D-386, `IMPLEMENTATION-TRACKER.md` R4-6 row, `apps/web/src/app.css` `.tab` rule, `e2e-qa/tabStrip.spec.ts` (new), `packages/ui/src/Tabs.test.tsx`, `packages/ui/src/Tabs.tsx`), plus the whole of `Tabs.tsx` for context, the `.tab`/`.tabs` rules of `app.css` (lines 148-169 and the mobile override at 766, after the "Mobile web slice 3" marker at 756), `CLAUDE.md`, `docs/review-records/TEMPLATE.md`, the relevant parts of `docs/UI-UX-DESIGN-SPECIFICATION-v1.0.md` and `docs/VISUAL-LOCALIZATION-QA.md`, `playwright.qa.config.ts`, `playwright.config.ts`.
* **Checks run (commands and results):**
  - `npm ci` then `npm test` (src/frontend, all workspaces): 132 files / 2246 tests passed; 3 / 108 passed; 19 / 328 passed.
  - `npm run typecheck` (workspaces + `typecheck:e2e`): exit 0.
  - `npm run build`: built, exit 0 (only the existing chunk-size warning).
  - `node tools/verify/check-qa.js`: `check-qa OK`.
  - `QA_CHROMIUM_PATH=/usr/bin/google-chrome npx playwright test -c playwright.qa.config.ts tabStrip`: 12 passed (AR and EN at 1920x1080, 1366x768, 960x600; logged geometry shows the active tab fully visible after End and after shrinking to 220 px, long label 160 px wide, 62 px (AR) / 76 px (EN) high).
  - `E2E_CHANNEL=chrome npx playwright test` (whole smoke suite, `playwright.config.ts`): 227 passed.
  - Mutation checks (restored afterwards, working tree clean): (a) `Tabs.tsx` from origin/main: 3 of the 5 new unit tests fail (resize, label/badge, text-size); (b) `reveal` made a no-op: 10 unit tests fail; (c) `Tabs.tsx` and `app.css` from origin/main with the e2e spec at 1366x768: all 4 e2e tests fail (resize re-reveal, long label 322/412 px wide and 40 px high); (d) `direction` removed from the reveal effect's dependencies: all 32 unit tests still pass (see M-1).
  - Screenshots opened and inspected: `ar/en-1366x768-strip300`, `ar/en-960x600-strip300`, `ar/en-1366x768-longlabel`, `ar/en-960x600-longlabel`. The active History tab (السجل) is fully visible, with its focus/active styling inside the strip, and the fade sits on the side that hides "Lines" (السطور) (inline-end in EN, mirrored in AR). The long label wraps to 3-4 centred lines inside the 160 px strip, nothing clipped, and the active underline spans the full tab. Identity (number, status) and Cancel/Save stay visible. No new UI strings; the long test labels exist only in the spec.
* **Findings:** 0 Critical, 0 High, 1 Medium (M-1), 4 Low (L-1 to L-4).
  - Correctness review, no defect found: the RO callback only changes `scrollLeft`, which changes no observed box size, so no ResizeObserver loop (the scroll event only updates the fade attributes, which affect the mask, not layout); bounding-box deltas make the scroll sign-agnostic, so RTL negative `scrollLeft` is handled (verified in the AR unit and e2e cases); only the tablist scrolls, never the window; no-op when the strip fits or is wrapped (phones); roving tabindex, `aria-selected`, keyboard and panels are unchanged and the tests assert one `tabindex=0` per strip. CSS: `.tab` uses `max-width:100%` with `flex:none`, so tabs that fit keep their max-content width; logical properties only; shared rule, no per-screen CSS; the `.tab` min-height override after the "Mobile web slice 3" marker still applies.
  - **Medium M-1** `Tabs.test.tsx` "re-reveals when a label or badge changes the geometry, and when the language direction flips" never flips the direction, and the e2e title "selection and input kept across resize" types no input. Mutation (d) proves the `direction` dependency that D-386 claims is untested. Resolution required: add a direction-flip assertion (re-render with the other locale and a geometry that needs a reveal, no label change) and type into a panel field before the resize and assert the value afterwards, or reword both titles and D-386 to match what is tested. Open.
  - **Low L-1** D-386 says the re-reveal runs "through the existing `ResizeObserver`", but the diff adds a second observer on the same elements (strip and every tab) next to the one used by `measure`. Behaviour is correct; reword D-386 or fold `reveal` into the existing observer. Open (doc wording).
  - **Low L-2** D-386's "Known limit" names only a resize. A label or badge change (for example the first edit turning `dirty` on) also brings the selected tab back if the user had scrolled the strip away by hand. Only the strip moves (no focus or page scroll), so this is acceptable, but the limit should say so. Open (doc wording).
  - **Low L-3** `revealRef` is redundant: `reveal` is a stable `useCallback(..., [])`, so the observer could call `reveal` directly. Also, the app.css comment "narrow windows: scroll the strip, never wrap" now sits next to a rule that wraps a label inside a tab and could mention the R4-6 exception. Code clarity only. Open.
  - **Low L-4** `e2e-qa/tabStrip.spec.ts` runs only through the manual `qa:screens` config (no workflow runs `playwright.qa.config.ts`), so its geometry evidence is local, not CI-enforced. The CI-enforced coverage is the jsdom unit tests. Record this in the evidence or the tracker. Open.
  - Observation (no action): `.tab` now sets `line-height: var(--leading-tight)`, which D-386 does not mention. Single-line tabs keep their 2.5rem/2.75rem min-height, so the change is visible only on wrapped labels. A label wider than the unfaded zone still gets the edge fade at its far end when more tabs follow (seen on the long-label shots); this is by design (`pad = 0`) and the text stays readable.
* **Blocker or High findings open:** none
* **NOT VERIFIED:** hosted GitHub Actions on 796ab436 (GraphQL `gh pr checks` is unavailable from this session; the lead must verify with `verify-head.js`); Tauri desktop build/compile check (not run by this reviewer; the change is in the shared component and CSS only, with no platform adapter); screenshots at 1920x1080 were produced but not opened; manual browser zoom or OS text-size change in a real browser (covered only by the jsdom RO-fire unit test).
* **Initial verdict at 796ab436:** request changes (superseded by the confirmation below)

## Author response (to the review of 796ab436)

* **M-1 fixed.** New unit test "flipping the language direction re-reveals the selected tab" flips en to ar through `setLocale` with no label change and no resize event and asserts the reveal (`scrollLeft` -23). Mutation: removing `direction` from the reveal effect dependencies now fails exactly that test (1 failed, 32 passed); restored afterwards. The e2e now types "r46-typed" into the first panel's field before End and the resize and asserts the value afterwards, in both locales at all three sizes.
* **L-1, L-2 fixed (D-386 wording):** second observer named as such; the known limit now covers label/badge changes; `line-height` mentioned.
* **L-3 fixed:** `revealRef` removed (the observer takes `reveal` directly); the app.css comment now states the R4-6 wrap exception.
* **L-4 recorded** in D-386 and the tracker: `tabStrip.spec.ts` runs only through `qa:screens`; CI enforces the unit tests. No workflow was changed.
* Re-run after the fixes: web `npm test` 132/2246, 3/108, 19/329 passed; `npm run typecheck` (with e2e) clean; build OK; `check-qa` OK; tabStrip e2e 12 passed. The whole smoke suite was not re-run (no change to anything it covers beyond the earlier 227-pass run); hosted CI and Tauri check remain NOT VERIFIED.

## Reviewer confirmation at 6aca3ed86ee6a894a0aea4444d417f28975180d3

* **Scope:** the FULL diff `git diff origin/main...6aca3ed8`, not just the delta: 7 files, namely the six reviewed before plus this record. The merge base is 82316de1, which equals `origin/main` at the time of the confirmation, so `main` is not ahead and nothing conflicts. Same separate reviewer agent and own worktree as above.
* **Fixes checked:**
  - M-1: the new unit test flips en to ar through `setLocale`, with no label change and no resize event, and asserts `scrollLeft` -23 (pad 28 minus left 5). Mutation re-run by the reviewer: with `direction` removed from the reveal effect's dependencies, exactly that test fails (1 failed, 32 passed); the file was restored afterwards and the tree is clean. The e2e test now fills a field in the first panel before End and the resize and asserts its value afterwards. The locator re-resolves to the same field once the first tab is active again, so a lost value would fail the test.
  - L-1 and L-2: the D-386 wording is now accurate (it names the second observer, the label/badge known limit and the line-height).
  - L-3: `revealRef` is removed. `new ResizeObserver(reveal)` is correct, because `reveal` ignores its arguments and is stable; the effect deps are `[tabKey, reveal]`. The app.css comment states the R4-6 exception.
  - L-4: recorded in D-386 and the tracker; no workflow was changed.
  - No new issue was found in the full diff.
* **Checks re-run by the reviewer at 6aca3ed8:**
  - `npm test`: 132/2246, 3/108 and 19/329 passed.
  - `npm run typecheck`, including e2e: exit 0.
  - `npm run build`: exit 0.
  - `node tools/verify/check-qa.js`: OK.
  - tabStrip e2e (`QA_CHROMIUM_PATH=/usr/bin/google-chrome`, QA config): 12 passed.
  - Whole Playwright smoke suite (`E2E_CHANNEL=chrome`): 227 passed.
* **Findings:** none open. M-1 and L-1 to L-4 are fixed in 6aca3ed8.
* **Blocker or High findings open:** none
* **NOT VERIFIED:** hosted GitHub Actions on the final head (the lead verifies with `verify-head.js` from `main`); the Tauri build check; the new screenshots were not reopened (the fixes change no rendering beyond the earlier inspected state).
* **Verdict:** approve
