# Independent review record

* **Pull request:** none yet (branch claude/ui-datatable-rowfocus, batch 1-2 cloud integration)
* **Head SHA reviewed (full 40 characters):** 3351997306db17fc58277a876239e4e391131d31
* **Reviewer context:** separate Claude subagent (model family Sonnet 5.5), fresh worktree /home/user/wt-rev-rf, NOT the author's context; prompt: independent full-diff review of useRowFocus, useRowSelection single mode and the app.css line against DS-16, with mutation checks. Instructions came only from the lead brief and CLAUDE.md.
* **Scope read:** FULL diff origin/feature/batch-1-2-cloud...HEAD (6 files: DS-16 spec addendum, app.css, DataTable.tsx, DataTable.test.tsx, index.ts, useRowFocus.ts); app.css focus token and scroll-padding rules.
* **Checks run (commands and results):** packages/ui `npx vitest run`: 454 passed (454). apps/web `npx tsc --noEmit`: exit 0. `node tools/verify/check-qa.js`: check-qa OK. Mutations on DataTable.test.tsx (each reverted with git checkout): M1 remove `e.target !== row` guard: 1 test fails (caught). M2 single mode toggle disabled: 1 fails (caught). M3 every row tabIndex 0: 3 fail (caught). M4 disable the focus-restore layout effect: 17/17 still PASS (NOT caught).
* **Findings:** 1 Medium, 3 Low, 0 Critical/High (details below)
  * Medium, DataTable.test.tsx test "moves focus to the replacement row when the focused row is removed": asserts `activeElement === rowEl("c") || activeElement === body`, so it passes with the restoration effect removed (mutation M4). The "focus survival on refresh" claim in useRowFocus.ts and DS-16 is therefore unproven. Fix: assert `rowEl("c")` has focus (jsdom removal of the focused element sets activeElement to body, then the layout effect must refocus); also assert focus for the position-fallback case in the "drop b" test.
  * Low, app.css line 1254 and DataTable sticky header: no `scroll-padding-block-start` for the sticky thead, so a row focused via ArrowUp could be scrolled under the sticky header (WCAG 2.4.11 Focus Not Obscured); the existing root rule only pads the block end (footer/sticky bar). Cannot be measured here; DS-16 B-gate geometry tests should assert the focused row is not covered.
  * Low, useRowFocus.ts: no PageUp/PageDown (ARIA grid optional); Ctrl+Home/End deliberately ignored; acceptable, note only.
  * Low, new CSS rule appended after a media block at end of app.css (placement only); uses the existing `--color-focus` token, no new tokens or per-screen values (OK).
  * Verified OK: opt-in (rowNavigation undefined spreads nothing; "renders unchanged" test; useRowSelection default multi unchanged, returned object only gains `mode`); ARIA grid with row focus, aria-selected only when selection supplied, aria-multiselectable only in multi; roving tabindex gives one tab stop (M3 caught); Left/Right unused so RTL equals LTR (test runs en and ar); keys from inner controls ignored (M1 caught); a responsiveRows role="table" is overridden by role="grid" when rowNavigation is given (spread order), acceptable.
* **Blocker or High findings open:** none
* **NOT VERIFIED:** real browser behaviour (focus restoration when the focused node is removed, scrollIntoView under sticky header, focus ring visibility and contrast), Tauri build, RTL visual rendering, screen reader announcements, Playwright geometry/screenshots; none available in this environment.
* **Verdict:** approve

## Design fidelity (required for every PR that changes a visible screen, layout, component, token, workspace tool or UI string; otherwise write "no UI effect" and why)
* **References inspected (path or image name; the reviewer opened each personally):** docs/strategy/design/specs/DS-16-RECONCILIATION-WORKBENCH-AND-ALLOCATION-READ.md (section addendum and acceptance criteria read); no approved reference images or production screenshots inspected, so this review is functional-only.
* **Requirement checklist (ID, requirement, measured value vs target, DONE / DEFERRED with tracker row / OPEN):** keyboard row nav source-level DONE; geometry criteria B9, B10, A9 and focus-not-obscured OPEN (no screen consumes the component yet).
* **Side-by-side image paths (reference vs production, per screen, locale, viewport, tool state):** none
* **Measured values (gates G1 to G8 of `docs/DESIGN-FIDELITY-DOD.md`, rechecked by the reviewer):** none measured
* **Evidence layers (source / browser mock / real backend / native Windows/Tauri), each stated separately:** source and jsdom unit tests only, rerun by me; browser, real backend and native NOT VERIFIED.
* **Design verdict:** functional-only (references not inspected; the design gate stays open)

## Delta confirmation (head a21e5d077f9e1a3cc418f3796de081804f5f023a, was 3351997306db17fc58277a876239e4e391131d31)
* Delta read: 2 files (app.css +1 line, DataTable.test.tsx). Component code unchanged. The full-diff review above still stands for the final head.
* Medium (weak focus-survival test): CLOSED. The test now asserts `rowEl("c")` toHaveFocus strictly and the "drop b" test asserts c has tabindex 0. My mutation (disable the restore layout effect) now fails 1 test (previously 17/17 passed); reverted.
* Low (sticky header): addressed in source: `.dt-wrap.sticky-head { scroll-padding-block-start: calc(var(--control-height) + var(--table-pad-y)); }`; both tokens exist in packages/ui/src/tokens.css, no new tokens. The effect (focused row not under the sticky thead) is NOT VERIFIED without a browser; the header height may also differ from control-height plus pad (heading padding), so the geometry gate must still assert it. Remains Low.
* Rerun: packages/ui vitest 454 passed (454); web tsc exit 0; check-qa.js OK.
* No Critical/High open. Delta verdict: approve (the original request-changes Medium is fixed; browser, Tauri, design fidelity remain NOT VERIFIED and the design gate stays open).
