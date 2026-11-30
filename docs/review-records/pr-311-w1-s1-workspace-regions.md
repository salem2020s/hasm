# Independent review record

* **Pull request:** #311 (W1-S1 workspace layout regions: `packages/ui` WorkspaceLayout/WorkspaceFrame, AppShell, main.tsx, app.css, messages.base.ts, playwright.config.ts, e2e/workspace-regions.spec.ts, docs/PHASE-UI-1.md)
* **Head SHA reviewed (full 40 characters):** f4c4d1d0bc50b6447b4c40b15f89d0a0418be512
* **Reviewer context:** separate reviewer agent (Claude Opus family, claude-opus-5-5), not the author's context. Prompt: independent adversarial review of the FULL diff `git diff origin/main...origin/feature/w1-s1-workspace-regions` against docs/WORKSPACE-AND-LEARNING-PLAN.md (W1-S1), D-285, D-027/SRS 118, docs/PHASE-UI-1.md and the owner requirements; third round after the fixes for round 1 (e1874f3: M1, L1-L5) and round 2 (50d1765: M2, L6-L8). The delta 50d1765..f4c4d1d was checked in detail: ResizeObserver footer height, root scroll-padding, the test-only VITE_E2E_WORKSPACE hook, L6-L8.
* **Scope read:** full diff vs origin/main; the delta in WorkspaceFrame.tsx, WorkspaceLayout.tsx/test, app.css, main.tsx, playwright.config.ts, e2e/workspace-regions.spec.ts, PHASE-UI-1.md; context: AppShell.tsx, app.css shell/drawer/dialog/sticky/overflow rules, App.tsx Gate, unsaved.tsx, tauri.conf.json (beforeBuildCommand/frontendDist), the packaging and e2e workflows (desktop-package, windows-test-package, frontend, frontend-selfhosted, linux-verification).
* **Checks run (commands and results):** in a clean detached worktree at f4c4d1d:
  - `npm ci`, `npm run typecheck` and `npm run build` (without the flag) all succeeded.
  - `npm test`: ui 120 and api-client 98 passed; web 1448/1449. The one failure is `ledger.test.tsx` "document numbering screen" (prefix "JVGL" instead of "GL"), which is intermittent and pre-existing: 1 failure in 8 runs of the file with origin/main's sources and 1 in 5 on the PR, while the filtered test passed 6 out of 6 on both.
  - Production dist grep: no `__hasmWorkspace`, `e2e status`, `e2e bottom` or `data-e2e`, so the hook is compiled out.
  - Playwright full suite with a temporary uncommitted config (Chromium 1243 executablePath, trace off): 112 passed. This includes the 2 new workspace e2e tests and my extra temporary mid-page test.
  - Stronger real-browser checks:
    - Temporary e2e test with a field and a message mid-page: passes with the rule. With the `:root scroll-padding-block-end` rule removed it fails, and the author's scrollIntoView test fails too (2 failed), so the rule is guarded in e2e.
    - Ad-hoc harness on the built CSS (fields every 120 px, sequential Tab, 300 px bottom panel plus status bar): focus ended under the footer in 14 of 20 Tab steps without the variable and 0 of 20 with it. This confirms the Tab fix.
    - No "ResizeObserver loop" messages in the e2e logs.
  - Mutations, each reverted, all detected:
    - `update` moves the registrant to the top -> stack test fails (L6 now non-vacuous).
    - Splitter unmount cleanup removed -> the drag-unmount test fails (L7).
    - `removeProperty` of the footer variable removed -> the footer-height test fails.
    - The round-2 mutations (stack restore, save once on release, Escape `defaultPrevented`) stay covered by the same tests.
  - Hosted checks on f4c4d1d at review time: every completed check is success or skipped; e2e-fullstack was still in progress.
* **Findings:** 0 Critical, 0 High, 0 Medium open. Fixed since the previous round, verified: M2 in f4c4d1d (ResizeObserver publishes `--workspace-footer-height` on the root, read by `:root { scroll-padding-block-end: var(--workspace-footer-height, auto) }`, removed on hide; default `auto` = the initial value, so pages without a footer are unchanged; setting the variable does not change the footer's size, so no ResizeObserver loop); L6 (test now updates a lower registrant and is mutation-killed); L7 (unmount releases the drag); L8 documented. Test hook: `import.meta.env.VITE_E2E_WORKSPACE === "1"` is replaced at build time and dead-code-eliminated, verified by the dist grep. No runtime switch exists. The variable is set only in Playwright's `webServer.env`. Packaging (desktop-package, windows-test-package) and Tauri (`beforeBuildCommand: npm run build`) rebuild without the flag and run no Playwright, so a test build cannot leak into an artifact. Even in a test build, `window.__hasmWorkspace` exposes layout actions only, no data, authorization or server call. playwright.config.ts is not a protected file. Remaining Lows:
  - **Low L9** e2e/workspace-regions.spec.ts Tab test: with one field after a 2400 px spacer, Chromium centres the newly focused field, so this test passes without the CSS rule. The scrollIntoView test guards the rule, and the harness above proves the Tab behaviour. Follow-up: Tab through closely spaced fields so this test also fails without the rule.
  - **Low L10** pre-existing intermittent `ledger.test.tsx` document-numbering failure. It reproduces with origin/main's sources and is not related to this PR. Record or fix it separately; reruns must not hide it.
  - **Low L11** running `npm run e2e` locally leaves a test-flagged build in apps/web/dist. Every packaging path rebuilds first, so this matters only for manual use of a stale dist.
  - **Low L1/L3/L8** documented follow-ups in PHASE-UI-1.md (W1-S2/W1-S6/W2).
* **Blocker or High findings open:** none
* **NOT VERIFIED:** WebView2/Tauri runtime behaviour of `inert`, sticky and scroll-padding (no Windows here; same Chromium engine family); the Tauri build; e2e-fullstack and any check still running on f4c4d1d at review time (the merge gate must confirm all required checks with verify-head on this exact SHA).
* **Verdict:** approve
