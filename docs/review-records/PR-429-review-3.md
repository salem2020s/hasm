# Independent review record

* **Pull request:** #429 (UI slice 7b: journal pilot of the interactive assistant, D-371): delta re-review after the bilingual editorial review 1 fixes. It follows `PR-429-review-2.md`, which approved 666ea560.
* **Head SHA reviewed (full 40 characters):** 2939523c210aae33aec511b4d01d6acf135b209f
* **Reviewer context:** separate review agent (Claude Opus family, model claude-opus-5-5), NOT the author's context. It is the same reviewer as reviews 1 and 2. The lead asked for a delta code review of `666ea560..2939523c`, checked against the full diff with `origin/main`. This is a MODEL-BASED review: it claims NO human accounting sign-off and NO native-language editorial sign-off. The editorial review is separate.
* **Scope read:**
  - The delta `git diff 666ea560..2939523c` (one commit, 9 files, +31/-27): `app.css` (sticky `.guide-actions`), `guideContent.ts`, `fieldHelp.ts`, `learning/pages/journal.ts`, `messages.guided.ts`, three test files and the slice document.
  - The full diff `git diff origin/main...2939523c`, which already contains `origin/main`.
  - Confirmed NO change since 666ea560 in `pages/Journal.tsx`, `journalAssist.ts`, `GuidedHost.tsx`, `events.ts`, `highlight.ts`, `settings.tsx`, `journalAssistEvents.test.tsx` (the 16-combination payload test), `learningAssistantPurity.test.ts`, `test-support/` and `noInteraction.test.ts`.
* **Checks run (commands and results):**
  - `session-lock.sh verify-owner --for finish`: OWNER.
  - `npm ci`, `npm run typecheck`: pass. `@hasm/ui` 317/317, `@hasm/api-client` 107/107, `apps/web` 125 files 2151/2151 (the payload, purity and runtime tests included). `npm run build`: pass (`GuidedHost` 29.32 kB, 9.55 kB gzip). `check-qa.js`: OK.
  - `qa:screens e2e-qa/journalGuide.spec.ts`: 12/12. I opened AR 960x600 (step-account) and EN 1366x768 (explanation). Without the calculator, the sticky group sits at the bottom of the panel body and covers no form control, total, Save bar or primary action. The form's own field message and banner stay visible beside the explanation.
  - `E2E_CHANNEL=chrome npx playwright test`: 227 passed.
  - Hosted check runs on 2939523c: 11 succeeded, 8 skipped, none pending or failed.
  - Reviewer-only Playwright probes, not committed:
    - **Test setup:** a refused save at step 6 with the explanation shown, in EN/AR at 960x600 and 1366x768, with and without the calculator docked. The guide-actions rectangle was intersected with every form input, select and button, `jrn-metrics`, the Save bar and the calculator buttons. Each guide button was checked with `elementFromPoint`.
    - **Without the calculator:** no overlap with anything, every guide button is on top, and there is no horizontal scroll.
    - **Keyboard order:** DOM and Tab order is unchanged (Pause/Resume, Skip, Locate, Restart, Dismiss). `position: sticky` does not change the focus order.
    - **With the calculator docked:** see M1.
  - The same probe on `origin/main` (73e98c12) at 960x600 with Learning Mode and the calculator docked shows that the side region body (144-697) also runs past the dock top (400) and past the viewport there. The cause is therefore an existing workspace layout behaviour.
* **Delta content (accounting and test strings):**
  - The accounting meaning is unchanged or improved. Cash is one account name; the 500.000 JOD amount is spelled out ("five hundred dinars"); 2,000.000 to 1,500.000 and 1,999.875 still hold. The balance step now says "To save the draft before it balances, skip this step", which is true because the step verifies only `balanced`. The foreign-currency limit is stated in both languages.
  - The four changed test assertions match the new strings exactly (verified against `messages.guided.ts`, `fieldHelp.ts` and `guideContent.ts`). One test gained two assertions. No test was weakened, removed or skipped.
* **Findings:** 1 Medium, 1 Low.
  - MEDIUM M1 (`app.css .guide-actions` sticky, with the existing `workspace-region-body` sizing in `packages/ui` WorkspaceLayout):
    - With the calculator docked at the bottom, the side region body does not stop at the dock. At 960x600 the body spans 128-502 while the dock starts at 400, and the body does not scroll (scrollHeight = clientHeight = 374).
    - The sticky group is pinned to the body's bottom, which lies under the calculator. Restart and Dismiss (and, with a longer explanation, all five buttons in EN 960x600) are covered by `workspace-bottom` and cannot be scrolled into view. At 1366x768, Restart and Dismiss are covered when the explanation is shown.
    - Keyboard focus can still reach them, but the focused control is obscured (WCAG 2.4.11).
    - The guide never covers form controls, totals or the Save bar; the problem is that the guide's own controls are covered. The editorial claim that the sticky group "stays reachable at 960x600" is false with the calculator docked. The ASSISTANT-CONTRACT requires keyboard navigation with Learning, Information, Calculator and Widgets enabled together.
    - Review 1's calculator probe missed this; the same layout already clipped the in-flow controls at 1d5372fa.
    - Fix: constrain the side regions above the bottom dock in WorkspaceLayout, or reserve the dock height in the region body. Alternatively, record the limit with an owner-visible follow-up before merge, as the merge policy requires for unfixed Mediums.
  - LOW L8 (`learning/pages/journal.ts` details, EN): the 0.125 paragraph still says "cash on hand" while the account and the rest of the text now say "Cash". This is for the editorial follow-up.
* **Blocker or High findings open:** none
* **NOT VERIFIED:** screen-reader announcements in the Tauri runtime and the local Tauri compile (hosted `desktop-build` succeeded). Widgets and the Information panel combined with the calculator were not probed. Bilingual editorial quality was not assessed (separate review). No human sign-off is claimed. The `verify-head.js` exact-head gate was not run (it is the lead's merge step).
* **Verdict:** request changes
