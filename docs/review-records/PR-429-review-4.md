# Independent review record

* **Pull request:** #429 (UI slice 7b: journal pilot of the interactive assistant, D-371): delta re-review of the fix for `PR-429-review-3.md` M1, with an explicit regression review of the shared secondary-region CSS change.
* **Head SHA reviewed (full 40 characters):** ffff8074a4314b38bb3ff229531530ec8e3e11b6
* **Reviewer context:** separate review agent (Claude Opus family, model claude-opus-5-5), NOT the author's context. It is the same reviewer as reviews 1-3. The lead asked for a delta review of `2939523c..ffff8074` plus a regression check of every secondary panel. This is a MODEL-BASED review: it claims NO human accounting sign-off and NO native-language editorial sign-off. The editorial review is separate.
* **Scope read:**
  - The delta (one commit, 3 files, +37/-4):
    - `app.css`: `.workspace-secondary` `max-block-size: calc(100vh - var(--workspace-footer-height, 0px))`, and the sticky `.guide-actions` was removed;
    - `learning/pages/journal.ts`: EN "the cash";
    - `e2e-qa/journalGuide.spec.ts`: a new calculator-docked test.
  - The full diff `git diff origin/main...ffff8074`, which already contains `origin/main`.
  - Read `WorkspaceFrame.tsx`, which sets `--workspace-footer-height` from the measured sticky footer (bottom dock plus status bar) with a ResizeObserver and removes it when there is no footer. Also read the drawer rules: `.workspace-secondary.is-drawer` and `.is-drawer-wide` keep `max-block-size: none` with higher specificity, so drawers are unaffected.
  - No change since 666ea560 to `Journal.tsx`, `journalAssist.ts`, `GuidedHost.tsx`, `events.ts`, `settings.tsx`, the payload test, the purity scanner or the runtime no-interaction test.
* **Checks run (commands and results):**
  - `session-lock.sh verify-owner --for finish`: OWNER.
  - `npm ci`, `npm run typecheck`: pass. `@hasm/ui` 317/317, `@hasm/api-client` 107/107, `apps/web` 125 files 2151/2151. `npm run build`: pass. `check-qa.js`: OK.
  - WHOLE `qa:screens` suite: 115 passed, 276 screenshots. It covers the slice-2 workspace (closed, learning, learning+info, combined, wide drawer), the slice-5 calculator, the slice-4c pagination, the journal editor, learning preferences and the journal guide including the new calculator-docked test.
  - I opened EN 960x600 `journal-guide--calculator-docked`: every guide control sits above the dock, and the region ends at the dock.
  - I opened AR 960x600 `workspace-journal--wide`: the wide-panel drawer is full height over the dock, as before.
  - I opened EN 1366x768 `workspace-journal--combined`: the Learning and Information tabs and the docked calculator do not overlap.
  - `E2E_CHANNEL=chrome npx playwright test`: 227 passed.
  - Hosted check runs on ffff8074: 11 succeeded, 8 skipped, none pending or failed.
  - D-371 is free on `origin/main`. The other open PR, #430 (011c1197), uses D-372.
* **Regression probe (reviewer-only Playwright spec, not committed):** EN/AR × 960x600, 1366x768 and 1920x1080 × journal new-entry page and home page × calculator closed, docked and float × Learning panel and Information panel, which is 72 measurements. For each I measured:
  - the region rectangle against the footer top;
  - the number of scrollable boxes inside the region (double scrollbars);
  - horizontal page overflow;
  - after scrolling every region scroller to its end, whether the region's last text or control is in the viewport and returned by `elementFromPoint`.

  Each was measured once with the page at the top and once scrolled to the bottom.
  - Calculator closed: unchanged, no clipping.
  - With the page scrolled, the region is always 0 to the footer top, with at most one scroller, no horizontal overflow, and the last item visible and on top in every combination. This fixes the `origin/main` behaviour for ALL secondary panels: there, at 960x600, the region body ran from 144 to 697, under the dock and past the viewport.
  - Drawer modes are unaffected.
* **Findings:** no Critical, High or Medium. Review-3 M1 is FIXED and the guide controls are reachable with the calculator docked. One Low is recorded:
  - LOW L9 (`.workspace-secondary` max height):
    - **Cause:** the region is `position: sticky; inset-block-start: 0` with `max-block-size: 100vh - footer`. While the page is at its top, the region starts below the top bar, so its last header-height of content (69 to 97 px) lies under the docked calculator.
    - **Cases seen:** a long Learning lesson on the journal at 1920x1080, and the Information panel at 960x600.
    - **Effect:** the content becomes visible as soon as the page is scrolled. The document always scrolls by at least the top-bar height when this happens, and the root `scroll-padding-block-end` keeps focused controls above the footer. Nothing is unreachable.
    - **Follow-up:** subtract the region's own top offset (for example `100dvh - footer - top-bar height`), or make the region body the only scroller sized to the visible space, and add a page-at-top assertion to the calculator-docked test.
  - Review 3 L8 is fixed ("cash on hand" became "the cash").
* **Blocker or High findings open:** none
* **NOT VERIFIED:** the four items below.
  - Widgets combined with the calculator, and the status bar alone, were not probed separately (the footer variable covers both).
  - Screen-reader output in the Tauri runtime and the local Tauri compile were not checked (hosted `desktop-build` succeeded).
  - Bilingual editorial quality was not assessed (separate review). No human sign-off is claimed.
  - The `verify-head.js` exact-head gate was not run (it is the lead's merge step).
* **Verdict:** approve
