# Independent review record

* **Pull request:** #337
* **Head SHA reviewed (full 40 characters):** dd3b37d7f84b53c5f8ce581729c556bf4fa42c7c
* **Reviewer context:** separate agent (independent adversarial reviewer subagent, Claude Opus family, model claude-opus-5-5), own detached worktree outside the author's checkout; not the author's context. Prompt: "Independent adversarial reviewer ... review the FULL diff `git diff origin/main...origin/feature/w2-s6-bottom-panel-widgets` (permission filtering, stale user/company isolation with mutation checks, null availableQuantity AR/EN, preference-key wipe, RTL/LTR + keyboard a11y, calculator state across tabs, case-colliding names, CSS placement, no weakened test, Web/Tauri parity)".
* **Scope read:** full diff origin/main (1262ca41)...dd3b37d7 (18 files, +794/-11): widgets/BottomPanels.tsx, WidgetsPanel.tsx, LowStockWidget.tsx, registry.tsx, widgetsModel.ts(+test), bottomPanel.test.tsx, widgetsPanel.test.tsx, e2e/widgets.spec.ts (head), Calculator.tsx, AppViewMenu.tsx, app.css, messages(.widgets).ts, api-client index.ts, PreferenceStore.ts, DECISIONS.md, workspace.md. Context read: ServerPreferenceStore.ts (wipeLocal/adopt/detach), auth.tsx handleError, Tabs.tsx, backend MinStockEndpoints.cs / MinStock.cs (permission and null availability), Program.cs JSON options.
* **Checks run (commands and results):** `bash scripts/session/disk-guard.sh ensure 15` (41 GB free); `npm ci`; `npm run typecheck` (all workspaces + e2e: pass); `npm test` (79 files/1598 tests, 3/102, 11/208: all pass); `git ls-files | tr A-Z a-z | sort | uniq -d` (empty); deleted-test-lines in diff: 0. Mutation checks on LowStockWidget.tsx (widgetsPanel.test.tsx, 17 tests): drop owner check in alive() -> 17 pass; drop ticket check -> 17 pass; drop both -> 1 fail; drop `shown` owner fallback -> 17 pass; drop cleanup `run.current++` -> 17 pass. Ad-hoc layout-effect probe (not committed): without the `shown` fallback the previous company's rows ARE committed to the DOM for one commit after an owner change; with it they are not.
* **Findings:** 1 Medium, 5 Low, no Critical/High:
  * Medium, apps/web/src/widgetsPanel.test.tsx:~120 (isolation tests) / LowStockWidget.tsx:110: the `shown = state.owner === owner ? state : loading` fallback is load-bearing (prevents one committed frame of the previous company's rows before the effect resets state) but no test kills its removal (RTL act flushes the effect first). Judgement on the "redundant guards": the owner check inside alive() and the cleanup `run.current++` are redundant with the per-load ticket (harmless defence in depth); the `shown` fallback is NOT redundant. Resolution required: add a test observing the committed DOM at layout time after an owner change.
  * Low, widgetsPanel.test.tsx "an older refresh never overwrites a newer one": requests never overlap, so it is vacuous (ticket removal survives). Make the first answer resolve after the second.
  * Low, WidgetsPanel.tsx:213-214: moving a widget to the first/last position disables the focused button and drops focus to body (unreachable with one registered widget today).
  * Low, app.css:497: `--radius-2` token does not exist (falls back to 4px; tokens are --radius-sm/md/lg); widget block is inserted inside the calculator block before `.calc-note` (top level, not in a media query: placement correct).
  * Low, Calculator.tsx:~142: stale docblock ("Registers the calculator as the bottom workspace region and returns its View menu entry") left above the new one.
  * Low, LowStockWidget: a user with the permission but no visible warehouse gets 403 from the server -> widget shows the error text rather than an empty state; "Open stock balances for more" has no link.
* **Blocker or High findings open:** none
* **NOT VERIFIED:** Playwright e2e (widgets.spec.ts web/desktop modes) and Tauri compile not run here; hosted CI status at this SHA not checked.
* **Verdict:** request changes

## Resolution

* **Medium (shown fallback untested):** fixed. New test "the previous owner's rows are not even committed for one frame ..." records the committed DOM in a layout effect after a company change; verified to fail when the `shown` owner fallback is removed.
* **Low (older refresh vacuous):** fixed. The refresh button is no longer disabled while loading, so the test starts two genuinely overlapping requests and answers the older one last; verified to fail when the ticket check is removed.
* **Low (focus on disabled move button):** fixed. After a move the focus goes to the still-enabled opposite move button when the pressed one becomes disabled; tested.
* **Low (`--radius-2`):** fixed, now `--radius-md`.
* **Low (stale Calculator docblock):** removed.
* **Low (no visible warehouse, no link):** a 403 (other than `mfa_enrolment_required`, which still goes to the shared handler) is shown as an explanatory empty state ("no warehouse whose stock you may view") and is not passed to the error handler; "Open stock balances" is a button navigating to `/inventory/stock-balances`, whose route needs the same permission `company.stockbalance.view` that offers the widget. Tests added for both.
* Recorded in D-307 (see update).
