# Independent review record

* **Pull request:** #339 (feature/w1-s5-typography-tokens, W1-S5 text size and density, D-309), review 2
* **Head SHA reviewed (full 40 characters):** 7c92c618885da0cf045c3a33d9f0a4d7c8cdcca9
* **Reviewer context:** separate agent (independent reviewer subagent, Claude model family, Opus 5.5), own detached worktree, not the author's context. Prompt: "Independent reviewer, PR 339, head 7c92c618 (previous 0c8f77e0). Review the FULL diff `git diff origin/main...origin/feature/w1-s5-typography-tokens` and delta 0c8f77e0..7c92c618; confirm with mutation checks M1 (default pixel-identical, new default-value test fails when a token changes) and M2 (View menu max-block-size/overflow at xlarge+comfortable on 390x667 and 844x390, keyboard reachability, no focus trap, resize handler cleanup, RTL); Lows fixed; run disk guard, vitest, typecheck, check-docs; report hosted check-runs."
* **Scope read:** full diff origin/main...7c92c618 (12 files: docs/DECISIONS.md, docs/review-records/PR-339-review-1.md, AppViewMenu.tsx, app.css, messages.view.ts, e2e/display-preferences.spec.ts, DisplayPreferences.ts/.test.tsx, PreferenceStore.ts, ViewMenu.tsx, index.ts, tokens.css) and the delta 0c8f77e0..7c92c618 (6 files).
* **Checks run (commands and results):**
  * `bash scripts/session/disk-guard.sh ensure 15`: free 34 GB.
  * `npm ci`, `npm run typecheck` (src/frontend): exit 0.
  * `npm test` (vitest): 80 files / 1617, 3 / 105, 12 / 219 passed.
  * `node tools/verify/check-docs.js`: passed.
  * Playwright (local chromium-1243, temporary config, removed): display-preferences + view-menu specs plus a temporary probe (removed): 19 passed. Probe at 390x667 and 844x390, EN LTR and AR RTL, xlarge+comfortable: menu bottom 659/382 px (inside), inside horizontally, no page h-scroll, menu actually scrolls (scrollHeight > clientHeight), End/Home/25x ArrowDown keep the focused entry in viewport, viewport shrink while open refits, Tab leaves the menu (no trap, menu closes), window resize listener count back to baseline after 4 open/close cycles and after close (no leak).
  * Mutations M1 (DisplayPreferences.test.tsx, each reverted): `--text-key` 1.1->1.0625rem fail; `--text-2xs` changed fail (2); `--control-height-lg` changed fail; `.calc-key` back to `--text-lg` fail; `.fav-heading` to `--text-xs` fail. Survived: `--table-pad-y` default changed to `--space-3`; `.calc-display` switched to `--text-xl`.
  * Mutations M2 (e2e, rebuilt): JS fit disabled -> both new short-viewport tests fail (738 > 668, 410 > 391); JS fit and CSS bound removed -> both fail. Non-vacuous.
  * Hosted check-runs of 7c92c618 (REST): secret-scan, ci-guard, dependency-scan, docs-traceability, guard-selftest, frontend-build-test, e2e-smoke, picomatch-policy-validation, desktop-build success; e2e-fullstack and picomatch-artifact-inspection in_progress at review time; 8 duplicate runs skipped. PR mergeable=true (state unstable while checks run).
* **Findings:** none Critical, High or Medium; four Low.
  * Low, packages/ui/src/DisplayPreferences.test.tsx:122: the default-value test does not pin `--table-pad-y` (= `--space-2`) nor the token chosen by the other replaced rules (`.calc-display`, `.drawer-close`, `.widget-title`, `.tab-error`); mutations survive. Values are identical today (verified by reading). Follow-up: extend the regexes/pins.
  * Low, packages/ui/src/tokens.css:42: `--text-key` is not redefined for `large`/`xlarge`, so calculator keys stay 17.6 px at extra large while `.calc-display` grows (at 0c8f77e0 they scaled via `--text-lg`). Follow-up: add +1/+2 px steps (1.1625rem / 1.225rem).
  * Low, docs/DECISIONS.md:294 (D-309 a): still lists the favorites heading as tokenised and does not mention `--text-key`. Follow-up: align wording.
  * Low (note), apps/web/src/app.css:437: the CSS `max-block-size` fallback alone does not keep the menu inside narrow viewports (topbar wraps taller than `--header-height`); the JS fit does. Fit does not react to visualViewport/scroll changes; menu closes on outside interaction, acceptable.
  * Review-1 Lows: vacuous order assertion fixed (now non-vacuous); unused `E` helper removed; attribute drop while shell unmounted accepted (cosmetic).
* **Blocker or High findings open:** none
* **NOT VERIFIED:** Tauri desktop run (no Windows toolchain; hosted desktop-build green); hosted e2e-fullstack and picomatch-artifact-inspection were still running at review time.
* **Verdict:** approve

* **Resolution (lead):** the four new Lows (default pinning of --table-pad-y and other replaced tokens, --text-key not scaling at large/xlarge, D-309 wording about the favorites heading, CSS fallback height) are accepted as recorded follow-ups; no Critical/High/Medium open.
