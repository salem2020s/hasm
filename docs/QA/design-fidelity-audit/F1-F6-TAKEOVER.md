# F1-F6 takeover: delivery and validation record (Claude, 2026-12-14)

Scope: delivery and validation only of Codex branch `codex/ui-f1-f6` (remote head `aa4f4ef69be5c1b022a0db6f6e144697a00db1de`, 32 commits ahead of main, 124 files). No redesign. Codex keeps design authority. No pin, tolerance or visual baseline was changed or regenerated. This record is source/browser (mock) evidence only; real-backend and native Windows/Tauri evidence are NOT VERIFIED.

Integration branch: `claude/ui-f1-f6-integration` (single writer, worktree `/home/user/wt-uif16`). History: Codex head `aa4f4ef6`, normal merge of `origin/main` (`d10ff019`), normal merge of `origin/claude/df03-pin` (`ab1ac97a`), the validation fixes below, then a second normal merge of `origin/main` (`4e09d531`; pin and checksum files still byte-identical to df03-pin 53443fa1, verifier 18/18).

## 1. State of the remote (step 1)
- All 32 Codex commits are on `origin/codex/ui-f1-f6` at the head above, including the DF-03 pin commit `d1dec44d` and the verifier mirror `d0738be6`; the RM-8 batch, F-3/F-4 changes and the evidence under `docs/QA/design-fidelity-audit/evidence/ui-f1-f6/` are present.
- Gaps found: (a) Codex reported full visual and smoke validation as "still in progress"; the full QA (`playwright.qa.config.ts`, 959 cases) had 10 genuine failures on the remote head (section 4); (b) the branch is a candidate against main `854c980d`; main has moved; (c) F-3 short-height remains partially open per Codex's own README (see 6); (d) the independent design-fidelity review is still pending; (e) no native/real-backend evidence.

## 2. DF-03 pin (step 2)
`known-gaps.json` `DF-03-content-cap` `content.w` 1738 (tolerance 2, contentPct 100/0.3, no other pin change) and `tools/verify/tests/known-gaps.test.js` (case value 1738, SHA-256 `37318208cca9df0eafaebcf79b1875b1c0e88825500d777fd9e2300af46319b7`) are byte-identical in Codex's `d1dec44d`/`d0738be6` and in `origin/claude/df03-pin` (53443fa1); the merge produced no change to either file. Verifier: 18/18. These are protected files: the integration PR needs the owner's `ci-change-approved` label. Note: the pin commits remain as Codex's two commits (prefix `protected(geometry-pin)`), not a separate `protected(verify-pin)` commit; split if the lead requires it.
Conflict resolved in `docs/COORDINATION.md` only (kept main's rows and added the df03-pin "Owner decisions 2026-12-14" section).

## 3. Results (Chromium 1243 from `/opt/pw-browsers`; hosted CI uses Playwright's own build 1194, which is not downloadable on this VM: results are indicative, hosted CI stays authoritative)
| Check | Result |
|---|---|
| typecheck (all workspaces + e2e) | pass |
| production build | pass |
| unit tests (web 2907, ui 444, others 118+...) | 2907 + 118 + 444 = 3469 passed, 0 failed (matches Codex's 3469) |
| `tools/verify/check-qa.js` | OK |
| `known-gaps.test.js` (protected verifier) | 18/18 |
| geometry suite (CI build flags, 1920x1080/1366x768/960x600, AR+EN) on the merged tree | 24/24, executed-run check OK, content.w pin 1738 holds |
| tab-strip 12 cases + executed-run check | 12/12 OK |
| Playwright smoke (`npx playwright test`) | 344/344 (before and after the fixes) |
| full QA suite `playwright.qa.config.ts` (959 cases), final merged tree before the last test-only fix | 958 passed, 1 failed (`quickAccessToolbar` ar 1366x768, a menu-open race, see 4.4); after the fix the spec passed 48/48 (8 repeats of all 6 cases). The complete suite was NOT re-run a second time on the very final head (about 20 min); remaining claim: 959/959 expected, 958 + 48/48 targeted verified |
| Tauri compile check | NOT VERIFIED: no GTK/WebKitGTK dev libraries, no cargo registry, no root provisioning/network; `src-tauri` untouched by this branch; hosted `desktop-build` is mandatory |
| real backend / PostgreSQL / native Windows | NOT VERIFIED |

## 4. Genuine validation breakages found and fixed (no design change, no baseline change)
1. `packages/ui/src/WorkspaceFrame.tsx`: regression from Codex commit `021e100d` (bisected): the tool-column measuring layout effect now runs without a tool bay and forces layout while a drawer opens, which applies `inert` and blurs the focused page element before the passive effect recorded the opener; focus was not restored after Escape (`e2e-qa/workspace.spec.ts:117`, AR and EN). Fix: record the opener in a layout effect declared before the measuring effect (focus-management a11y behaviour restored; no visual effect). workspace.spec 16/16 afterwards.
2. `e2e-qa/pagination.spec.ts`: in Arabic at 1920 the new Quick Access Find button's accessible name ("البحث عن الأوامر") matches the substring of the list search label; the selectors now use `exact: true` (parties, stock documents). 72/72 afterwards.
3. `e2e-qa/quickAccessToolbar.spec.ts` (6 cases): race, `End` was pressed before the opened menu had moved focus to its first item; the test now waits for the first item to be focused (assertions otherwise unchanged). 6/6 afterwards.
3a. After the second main merge: typecheck pass, build pass, unit 2907+118+444 = 3469, check-qa OK, geometry 24/24 (executed-run OK), tab-strip 12/12 (OK), smoke 344/344.
4. (4.4) `e2e-qa/quickAccessToolbar.spec.ts`: second race of the same kind, Enter pressed on the overflow-menu item before the opened menu focused its first item (about 1 in 24 runs); the test now waits for that focus first.

## 5. Screenshots and reference comparison
Inspected: `evidence/ui-f1-f6/approved-voucher-ar-1366x768.jpg` (receipt reference vs production receipt, payment, history, list) and `approved-panel-960x600.jpg` (Information Panel with calculator, AR/EN, Journal and Accounts). Production QA screenshots are generated into `src/frontend/qa-artifacts/<locale>/<viewport>/` (not committed; regenerated by `npx playwright test -c playwright.qa.config.ts`). Observations to the design reviewer (not re-baselined, not fixed by me): at 960x600 the Information Panel with calculator shows a clipped last row at rest (Accounts EN "Open an account from the tree to see its information"), reachable by keyboard scroll: this is the open F-3 short-height gap Codex lists (M-2 partial). Voucher production layout follows the approved reference structure (identity, fields, total, Lines/History tabs, action bar visible); no side-by-side pixel check beyond Codex's own sheets was made by me. A full independent design-fidelity inspection of all screens remains the reviewer's job.

## 6. Traceability (Codex's F-requirements to evidence, from `evidence/ui-f1-f6/README.md`)
F-1 navigation 182/56/320: geometry 24/24, `navigation-*.jpg`, `toolColumn.spec.ts`. F-2 History tabs: journal/cash/commercial specs in the QA suite. F-3 dynamic Information Panel height: `approved-panel-*.jpg`, `information-panel-geometry.json`; short heights OPEN. F-4 voucher: `approved-voucher-*.jpg`, `cash-voucher-reference.html`. F-5 quantity width: `quantity-widths.json`. F-6 display preferences: unit tests and QA specs. DF-03: pin 1738, verifier 18/18.

## 7. Remaining gates and honest design gaps
- Design gaps: F-3 Information Panel is clipped at rest at 960x600 and 1366x768 (keyboard scroll reaches it; Codex's open short-height item); Tauri compile NOT VERIFIED (no GTK/WebKitGTK, no cargo registry; `src-tauri` untouched); no independent design-fidelity review yet; real backend and native Windows NOT VERIFIED; browser is Chromium 1243, not the CI-pinned 1194.
- To do: hosted CI on the exact head (ui-geometry, e2e-smoke, desktop-build, check-qa, verification jobs), independent full-diff design-fidelity review, owner label `ci-change-approved` for the protected DF-03 pin files.
- Resume commands: from `src/frontend`: `QA_CHROMIUM_PATH=/opt/pw-browsers/chromium-1243/chrome-linux64/chrome npx playwright test -c playwright.qa.config.ts --reporter=list --trace off` (expect 959 passed); smoke needs `PLAYWRIGHT_BROWSERS_PATH` pointing to a directory with chromium-1194 symlinks to the installed 1243 build. Stop leftover `vite preview` processes on port 4173 before a run.
- Caches: `node_modules`, `dist`, `qa-artifacts`, `test-results` of this worktree deleted after the final run.

## 8. Review round 1 (independent design-fidelity review, REQUEST CHANGES) and the corrections
- F-A (Medium, fixed): at 960x600 with the Calculator docked the Accounts empty-state sentence was cut at rest (EN scrollHeight 156 vs 128; AR 138 vs 128); 1366x768 was already whole (measured 154/172 = clientHeight). Raising the scroll floor above 8rem was tried and rejected: it pushed the Calculator `=` key out of the viewport (calculator specs failed). Fix (CSS only, `app.css`, inside the existing `max-height: 680px` block): the Information Panel heading is visually hidden for every panel (it already was for list panels; the active tab names it; it stays in the accessibility tree) and the short tab section keeps a 7.5rem minimum (the RM-4 gate asserts at least 120 px). Result at 960x600: EN scrollHeight 123 within 128, AR 103 (min area 120): no line cut. Pins, widths, tolerances, baselines untouched; the 8rem budget and all existing assertions unchanged. New test: `toolColumn.spec.ts` "L3-CLIP accounts panel shows no line cut through its text at rest" (AR/EN x 3 sizes; verified to fail without the fix at EN 960x600). The Journal overflow stays (scroll shadow, focusable region). Screenshots inspected: f3-accounts-{ar,en}-{960x600,1366x768}.
- F-B (Medium): not fixed (needs a layout decision); tracker row UIF16-F-B in `REMEDIATION-ROADMAP.md` (RM-8b follow-up, Codex when usage resumes 2026-12-19).
- F-C (Low): not done: `tabindex=0` on `.workspace-tabsection` is asserted by L3-CLIP; tracker row UIF16-F-C (Codex).
- F-D (Low): confirmed no change needed: the voucher editor section is `tabIndex=-1` focused by script; the only outline rule is the global `:focus-visible` (3px), there is no `:focus` rule, so the ring shows only for keyboard-initiated focus per the browser heuristic.
- F-E: no action.
- Re-verification after the corrections: typecheck pass, unit 3469, check-qa OK, geometry 24/24 + executed-run OK, tab-strip 12/12 OK, QA subset (toolColumn, workbookCash, chequesReceivables, calculator, calculatorUnified, workspace, workspaceScroll, journalCombined, shellHeight) 157 passed, smoke 344/344, verifier 18/18.
