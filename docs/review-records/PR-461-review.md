# Independent review record

* **Pull request:** #461 (Revision 5 slice R5-1a: shared `ActionMenu`, header user group as one menu, header gap CSS, measured shell baseline, D-393; branch `feature/r5-1a-compact-hybrid-shell`)
* **Head SHA reviewed (full 40 characters):** f8a2f1161b1d2fea48d571abfbaa29352da0d331
* **Review history:** first full-diff review of `421adcacfd412f979f6f3ee9668408bd90ab275d` (request changes, F1 High; sections below up to the author response). This record is now bound to the fixed head: the re-review of the full diff `origin/main...f8a2f116` is at the end.
* **Reviewer context:** separate agent (Claude, Opus model family), NOT the author's context; own git worktrees (`hasm-rv-461` at the head, `hasm-rv-461-main` at `origin/main` `c45973ab` for before measurements and flakiness checks). Prompt: independent full-diff review of PR 461 against the R5-1a definition and policies in the Revision 5 tracker and package (CLAUDE-HANDOFF, IMPLEMENTATION-CHECKLIST, REGRESSION-SPEC, DESIGN-AND-ARCHITECTURE, ACCEPTANCE), owner approvals (Compact Hybrid shell, shared app-rendered menus, sidebar kept, no Edit menu/global Undo/Delete, no parallel design system, shell <= 100 px at 960x600, keyboard and focus return in AR RTL and EN LTR, drafts preserved, company isolation, vendor neutrality); verify measurements, keyboard/aria contract, Sign out guard, routes, permissions, language access, RTL, test adaptations, mutation claims, D-id collision, CSS placement; re-run the suites; inspect screenshots.
* **Scope read:** the FULL diff `git diff origin/main...421adcac` (34 files, +484/-46): `ActionMenu.tsx`, `ActionMenu.test.tsx`, `index.ts`, `App.tsx`, `app.css`, `messages.view.ts`, both `accountMenu.ts` helpers, `userMenu.test.tsx`, `e2e-qa/shellHeight.spec.ts`, every hunk of the 14 modified unit test files and the 6 modified e2e/e2e-fullstack specs, `docs/DECISIONS.md` (D-393), tracker rows R5-F001, R5-O1, R5-1a. Compared against `ViewMenu.tsx` and the `.view-menu*` CSS it reuses; PR description.
* **Checks run (commands and results):**
  * `npm ci`, `npm run typecheck` (web, ui, api-client, e2e): OK. `npm run build`: OK.
  * Full `npm test`: web 135 files / 2269 tests, api-client 3 / 108, ui 20 / 341: all pass (exit 0).
  * Flakiness: on `origin/main` `c45973ab`, `errorCodes.test.ts` (superset) and `journalAssistLatency.test.tsx` failed in 2 of 4 runs while a parallel full web suite loaded the 4-core host (load avg ~12; e.g. `expected 918 to be less than 755`) and passed otherwise. Both are timing-sensitive and flaky on `main` too; not caused by this PR.
  * `node tools/verify/check-qa.js`: OK. `node tools/verify/check-docs.js`: passed. `node tools/verify/scan-secrets.js .`: passed. `git merge-tree --write-tree origin/main 421adcac`: clean.
  * Playwright smoke suite (`e2e/`, `E2E_CHANNEL=chrome`, private network namespace for port 4173): 227 passed.
  * `qa:screens` (`QA_CHROMIUM_PATH=/usr/bin/google-chrome`): 220 passed, including `shellHeight.spec.ts`.
  * Shell height, re-measured (`.app-topbar`, production bundle, mock fixture, journal screen). AFTER (head): 69 px at 1920x1080, 1366x768 and 960x600, AR and EN, closed and combined; header tools on one row. BEFORE (`origin/main` `c45973ab`, same spec without the menu steps): 69 px at 1920x1080 and 1366x768; 960x600 AR and EN closed and combined 97 px (two rows). The PR's figures are confirmed.
  * Mutation checks (each restored afterwards; all caught): Escape in the menu without focus return (ui 2 + web 1 fail); `aria-current` dropped (2 + 2); Sign out without `guard` (web 6); menu runs the first action on open (4 + 7); language switcher removed from the header (web 4); Tab no longer closes (ui 2); outside press no longer closes (ui 2); Home removed (ui 2); `aria-expanded` removed (ui 2); header gap CSS removed (`shellHeight` fails EN 960x600 one-row assertion; AR still fits, so only one locale guards the CSS).
  * Test adaptations: every modified hunk replaces a direct button click with `chooseAccountItem(...)` or adds one click on `user-menu-button` before an existing assertion; no assertion was removed or loosened. `mfaPolicy` and `security` tests keep their `nav-security` / `aria-current` assertions after opening the menu.
  * Keyboard and Tab probe in the real bundle (temporary spec, removed): Tab from an entry closes the menu and moves to the next control (New entry); arrows/Home/End/Escape as claimed.
  * Popup position probe at narrow widths (temporary spec, removed; see F1, F2).
  * Screenshots opened and inspected: AR and EN at 1366x768 and 960x600, `closed`, `combined` and `user-menu-open`; AR and EN probes at 360, 390, 412, 600, 768 px with the menu open. 1366/960: menu stays in the viewport at the inline end in both directions, the entries are readable, language button one click, company context visible, no clipping.
  * D-393: present only on this branch among all remote branches and open PRs (#458, #459, #461); no collision. CSS is at `app.css:19-24`, before the `Mobile web slice 3` marker (line 762). Vendor neutrality: no competitor product, `Excel` or `Ribbon` in added lines.
  * Hosted CI on `421adcac` (check-runs API): every run completed `success` (duplicate event runs `skipped`), including `frontend-build-test`, `e2e-smoke`, `e2e-fullstack`, `desktop-build`, `docs-traceability`, `secret-scan`, `dependency-scan`, `ci-guard`.
* **Findings:** 1 High (F1), 1 Medium (F2, pre-existing), 4 Low (F3 to F6); details below.
  * **F1 High (fix required):** `ActionMenu` reuses `.view-menu-list` (`inset-inline-end: 0` relative to the button, no horizontal clamping). On phone widths in Arabic the user menu opens off-screen: measured menu / label boxes in px at viewport width 360: menu 221..445, labels 342..427; at 390: menu 251..475, labels 372..457; at 600: menu 461..685, labels 582..667. My notes, Security and Sign out are therefore NOT visible on an Arabic phone (the screenshot at 390 px shows only a blank box and a fragment of "تسجيل الخروج"). Before this PR they were three visible header buttons. Mobile web is supported (`docs/MOBILE-WEB.md`, 360/412 px, Arabic and English; `e2e-007` signs out from the header). Unit tests and `shellHeight` cover desktop sizes only; the PR states that no phone-width menu captures were made. Fix: clamp or flip the popup inside the viewport (for example in the existing `fit` layout effect, or a phone-width rule) and add a mobile e2e in AR and EN at 360 and 412 px that asserts the open menu and its labels are inside the viewport (the `insideViewport` helper in `mobile-auth.spec.ts` exists).
  * **F2 Medium (pre-existing, follow-up):** the View menu has the same popup CSS and also overflows at narrow widths (EN 360: -86..138; EN 390/412: -17..207; AR 412: 274..498). It is not introduced by this PR, but fixing the shared `.view-menu-list` positioning together with F1 is natural. Otherwise record it as a follow-up.
  * **F3 Low:** the tracker rows and the R5-1a status say "NOT merged, independent review pending". After the merge this text is stale and must be updated in the post-merge record. The slice status is appended to the `Depends` column of the slice table.
  * **F4 Low:** the R5-1a acceptance also asks for "first journal row and sticky actions reachable". `shellHeight` measures the top of `#content` on the journal list (69 px), not the first business row or the editor's sticky bar. D-393's "First journal content starts at 69 px" means the top of the content region. The existing `e2e-qa/journalEditor.spec.ts` (sticky bar) passes and the header only got shorter, so the risk is low. A more precise wording, or an editor measurement, is recommended.
  * **F5 Low:** `ActionMenu` duplicates the open/close, keyboard and fit logic of `ViewMenu` (~60 lines). Extracting it is acceptable as a follow-up when R5-1b builds the menu bar. No parallel styling: it reuses the View-menu classes.
  * **F6 Low:** `nav.account_menu` is in `messages.view.ts` (View-menu strings). Organisation only; AR/EN parity tests pass.
  * Observations, pre-existing and not counted: the shared `ConfirmDialog` does not return focus to its opener after Stay (recorded in D-393). In compact-nav mode at 960x600 the header tools sit at the top of the 69 px bar, not centred (same on `main`). A very fast ArrowDown followed by Shift+Tab within one animation frame can focus an entry after focus has left; this is the same `requestAnimationFrame` pattern as `ViewMenu`.
  * Scope and claims: the R5-1a status is recorded honestly as PARTIAL. R5-O1 is PARTIAL with the menu bar (R5-1b) NOT STARTED, so the "safe read-only command pilot" is not claimed. Not moving the language switcher is documented as a decision against a team proposal, and one-click access is asserted by tests. Routes, test ids, the `guard` on Sign out and the permission logic are unchanged: notes and security were unconditional before and still are, and `ActionMenu` has no permission logic. There is no backend, schema, company-scope or command change. Measurements are confirmed.
* **Blocker or High findings open:** none (F1 High, open at 421adcac, is closed at f8a2f116; see the re-review below).
* **NOT VERIFIED:** Tauri/Windows WebView, NVDA, IME, large text and comfortable density, and long names (no local webkit2gtk; the hosted `desktop-build` passed). `e2e-fullstack` was not run locally (it passed in hosted CI on this head). Real phones were not tested; the phone findings come from Chromium at desktop-profile viewports of 360 to 768 px.
* **Verdict:** approve

At `421adcac` the verdict was request changes: F1 (High) had to be fixed and re-reviewed, F2 fixed or recorded as a follow-up, and the Lows recorded. The verdict above applies to `f8a2f116` after the re-review below.

## Author response (to the review of 421adcac)

* **F1 (High) fixed.** New `useKeepInViewport` hook (`packages/ui/src/useKeepInViewport.ts`): after a header popup opens it measures the box and applies a physical `translateX` so it sits inside the window (8 px margin), re-run on resize; correct in RTL and LTR. Used by `ActionMenu`. CSS `max-inline-size: calc(100vw - var(--space-4))` added for `.view-menu-list` and `.help-menu-list`. New `e2e/mobile-menus.spec.ts` (AR and EN at 360, 412 and 600 px; user menu, View menu, Favorites menu): popup and every entry inside the window, every enabled entry focusable, no sideways page scroll; 18 pass. Mutation check: hook made a no-op, 5 of 18 fail, restored.
* **F2 (Medium) fixed together:** the same hook is applied to `ViewMenu`, `FavoritesControl` and `HelpMenu` (shared popup positioning), covered by the same spec (View and Favorites menus; Help only appears on pages with a walkthrough and is not in the spec).
* **F3 fixed:** tracker rows (R5-F001, R5-O1, R5-1a) and D-393 no longer say "not merged / review pending"; they point to PR 461 and this record for merge state.
* **F4 recorded:** D-393 and the tracker now say the measured content top is the top of `#content` on the journal list and that the first business row and sticky bar were not re-measured (`journalEditor.spec.ts` passes unchanged).
* **F5 recorded** as a follow-up in D-393 and the tracker (extract the shared open/close/keyboard logic when R5-1b builds the menu bar); not extracted here to keep this slice small.
* **F6 fixed:** `nav.account_menu` moved to `messages.base.ts` beside `nav.logout`.
* **Re-run on the new head:** typecheck (+e2e) OK; build OK; ui vitest 341 pass; web vitest 2269 pass (`--maxWorkers=3`; `errorCodes` superset and `journalAssistLatency` are load-flaky on main and were not weakened); smoke suite 245 pass (227 + 18 new); `qa:screens` 220 pass (incl. shellHeight); check-qa and check-docs OK. Screenshots inspected: AR and EN at 360 and 412 px with the user menu open (all three entries inside the window) and the View menu open (inside the window, in both locales); the AR/EN 960x600 and 1366x768 captures of the earlier run are unchanged by this fix (the hook only acts when a popup overflows).

## Independent re-review of f8a2f1161b1d2fea48d571abfbaa29352da0d331

Same separate reviewer agent (Claude, Opus family), not the author's context. The re-review read the FULL diff `origin/main...f8a2f116` (base `c45973ab`) and the delta `2e90bc1b..f8a2f116`: the new `useKeepInViewport` hook, its use in `ActionMenu`, `ViewMenu`, `FavoritesControl` and `HelpMenu`, the `max-inline-size` CSS, `e2e/mobile-menus.spec.ts`, the `nav.account_menu` key move, and the D-393 and tracker wording.

**Checks**
* Typecheck (including e2e), build, `check-qa`, `check-docs` and `scan-secrets` are OK. The branch merges into `origin/main` without conflicts.
* Full `npm test` run under heavy host load (load average around 20 on 4 cores): ui 341 and api-client 108 pass; web had 2266 of 2269 pass. The three failures:
  * `errorCodes` superset and `journalAssistLatency` are the timing tests that are also flaky on `main`.
  * `learningPreferences` failed once on a `findBy` timeout.
* Re-runs of the failing web tests:
  * All three together, twice: only `journalAssistLatency` failed, both times.
  * Each alone, three times: `journalAssistLatency` 1/1 and `learningPreferences` 13/13 passed every time.
  * Full web suite with `--maxWorkers=2`: 135 files and 2269 tests pass.
* Playwright smoke suite: 245 passed (227 plus the 18 new tests). `qa:screens`: 220 passed.
* `.app-topbar` re-measured at 1920x1080, 1366x768 and 960x600, AR and EN, tools closed and combined: 69 px everywhere, unchanged.
* Hosted CI on `f8a2f116`: every check-run completed `success` (duplicate event runs `skipped`), including `frontend-build-test`, `e2e-smoke`, `e2e-fullstack` and `desktop-build`.

**F1 and F2 on a real viewport**
* A temporary probe spec (removed afterwards) used the Pixel 7 profile at 360, 390, 412 and 600 px and desktop at 960 and 1366 px, in AR and EN.
* It covered the user, View, Favorites and Help menus. For every menu and size:
  * the popup box, every entry box and every entry's text box are inside the window;
  * there is no sideways page scroll;
  * Escape closes the menu and returns focus to its button.
* At 960 and 1366 px no transform is applied, so desktop placement is unchanged.
* The fit is re-run on resize: after opening and narrowing the window by 60 px, the menu stays inside.
* Changing the View menu's text size (default, large, extra large) while it is open keeps it inside the window at 360 and 412 px in both locales.
* I opened and inspected screenshots of the AR 390 px user menu and the EN 360 px View menu: all entries are fully readable.

**Hook**
* It resets the transform, measures once, and applies a single physical `translateX`. This is correct in both directions because it is computed from the box: AR shifts left, EN shifts right.
* It runs in a layout effect only while the menu is open, with no per-frame loop, so there is no layout thrash.
* It removes its resize listener on close or unmount.
* It does not touch focus, roving or content. It is called before `ViewMenu`'s early return, so the rules of hooks hold.

**Mutation and existing tests**
* With the hook made a no-op, `mobile-menus.spec.ts` fails 5 of 18 (AR 360 View; EN 360 user and Favorites; EN 412 View; EN 600 user). The hook was restored afterwards.
* No existing test or assertion changed in the delta; the only test file added is the new spec.

**Status of the earlier findings**
* F1 (High) and F2 (Medium): closed.
* F3: closed. The tracker and D-393 no longer carry merge state.
* F4: closed. The wording is now precise.
* F5: recorded as a follow-up for R5-1b.
* F6: closed. The key is now in `messages.base.ts`.

**New findings**
* **Low:** `mobile-menus.spec.ts` does not cover 390 px or the Help menu. My probe covered both and passed. A follow-up could add them.
* **Low:** the hook only re-places a menu when it opens or when the window is resized. If an open menu's content changes width (for example a Favorites list that changes while open), it is not re-measured. The text-size case was verified inside the window. A follow-up could add a `ResizeObserver` if needed.
* No Critical, High or Medium findings remain.

**NOT VERIFIED**
* Real phones, Tauri/Windows WebView, NVDA, and long names.
* `e2e-fullstack` was not run locally (it passed in hosted CI on this head).
