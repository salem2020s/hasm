# HASM Design Implementation Fidelity and Root Cause Audit (P0)

Status: audit only. No application code, test, CI or protected file was changed. No design revision is marked accepted. Documentation-only PR for independent (Codex) review.
Tested package: Windows Preview 16, built from `3dfb0f15bc244dc202b387bff3e3d8ab585c56a0` (the build-to-commit link is NOT VERIFIED: no tag or release exists). Compared with current main `0f5c9bb5` at audit time. The in-scope files (`tokens.css`, `app.css`, `WorkspaceFrame.tsx`, `adaptiveLayout.ts`, `BottomPanels.tsx`, `calculator/`, `Journal.tsx`, `components.tsx`, `fieldSizing.ts`) are identical at both commits, so every finding holds for both.

Detail files: `TRACEABILITY-MATRIX.md` (requirement IDs, DF-01..DF-09, lifecycle), `ROOT-CAUSE-ANALYSIS.md`, `REVIEW-QUALITY-ASSESSMENT.md`, `RENDERED-GEOMETRY-EVIDENCE.md` (+ `evidence/` images), `REMEDIATION-BACKLOG.md`, `ACCEPTANCE-GATES-AND-DOD.md`.

## 1. Verdict
The owner's observations are confirmed by source and by rendering. They are not isolated bugs. They come from a chain of process gaps: references that disagree with each other were never reconciled by the owner, deferrals were passed between slices, trackers had no rows for the gaps, and no automated or reviewer gate compared production with the reference. Green CI and merged PRs therefore did not establish design fidelity, and none of Revision 3, 4 or 5 has had final acceptance (R4-8 / R5-S8 not started).

## 2. Confirmed facts (Web-only, Chromium/Linux, mocked backend; nothing is verified on native Windows/Tauri)
| # | Fact | Evidence |
|---|---|---|
| 1 | Calculator always docks in a bottom region spanning the full main-column width (1680 / 1126 / 720 px at 1920 / 1366 / 960), always 200 px tall; the keypad box inside is at most 768 px (48rem cap; 696 px measured at 960x600 with only the calculator open) at the inline start, so the rest of the band is empty. | geometry evidence; `WorkspaceFrame.tsx:232-239`, `app.css:493`, `:584` |
| 2 | The calculator box (215-231 px) is taller than its 200 px region and is clipped at all three viewports (lower rows/Copy cut off). | geometry evidence (box bottoms 1155/1171, 843/859, 675/691 vs viewports 1080/768/600) |
| 3 | No side dock exists. The Codex Revision 3 and 5 references default to a ~320 px side rail at the inline end (R3 calculator 303x377); the bottom dock is only an optional toggle in R3. Revision 4 prose keeps the bottom dock. | evidence; TRACEABILITY REQ-CALC-3/5 |
| 4 | `--content-max: 72rem` (`tokens.css:96`) is applied to every screen (`app.css:323`): `.content` is 1152 px at 1920, 68.6% of the 1680 px main column (528 px unused, centred). R3 uses 1738 px; R5 lab business column 1561 px. The cap does not bind at 1366 or 960. | evidence |
| 5 | At 960x600 with the calculator open the journal shows 0 of 2 lines above the sticky footer (calculator only and combined, AR and EN). Revision 4 recorded this target as NOT MET, and R4-1 still merged. | evidence; `R4-1-EVIDENCE.md:18,30` |
| 6 | Field sizing roles are applied to 71 of 379 `<Field>` uses; the rest use equal stretched columns (`app.css:133`). Journal date/branch/description at 1920 are 168/256/638 px. | agent A; evidence |
| 7 | The journal lines grid has a fixed minimum width (`app.css:431`) and never reflows. | DF-06 |
| 8 | Geometry specs in `src/frontend/e2e-qa` run only through `npm run qa:screens`, which no workflow runs; one spec (`calculator.spec.ts:55` asserts that floating is unavailable at 1366/960, i.e. conditional float, not a side dock). | DF-08 |
| 9 | No owner decision or register row found by search authorises the bottom-only calculator (the owner-approved plan D-285, `docs/WORKSPACE-AND-LEARNING-PLAN.md:32,63`, mentions an optional widget area "dashboard and bottom panel" and lists the calculator as a widget, but does not authorise a bottom-only placement or dropping the side dock), the missing side dock or the 72rem cap. D-291 (bottom region was free), D-330 (centred, cap kept; fluid not evaluated) are agent decisions. | ROOT-CAUSE-ANALYSIS |
| 10 | Reviews verified function, mutations, accessibility and state preservation; no reviewer compared production side by side with the reference images. PR 443's review states it did not inspect the package's PNGs/PDF. | REVIEW-QUALITY-ASSESSMENT |

## 3. Root cause (summary)
1. Calculator: placed in the bottom region before any reference existed (D-291); the v1.0 spec mapped "bottom region = Calculator and Widgets" (`UI-UX-DESIGN-SPECIFICATION-v1.0.md:18`) and only required "floating and docked modes" (`:56`); PR 416 deferred the side dock to "a calculator redesign"; PR 423 (the redesign) kept separate regions "per slice 2" (`UI-SLICE-5-CALCULATOR.md:37`). Each deferral pointed at the other. A PR 423 reviewer wrote that the owner should be aware; it was not escalated.
2. Revision 3/5 (side rail, fluid) versus Revision 4 (bottom dock, capped column) conflict was never presented to the owner as a conflict.
3. Width: F-001 offered centred vs fluid; D-330 chose centred and kept 72rem; nothing revisited it after the v1.0 spec and Revision 4 required available width.
4. The Revision 4 evidence images were produced from the production bundle, so comparisons against them look correct and conceal the gap with Revision 3/5.
5. Trackers (PR 446, PR 504) have no rows for side dock, tool column, content-max or journal reflow, so the gaps were invisible to planning.

## 4. Lifecycle (approved vs implemented vs merged vs activated vs visually verified vs accepted)
Design approval: Revision 3/4/5 packages approved by the owner as references. Implementation and merge: partial (see matrix). Activation: the implemented parts are active in main (no feature flag for these). Visual verification: self-captured screenshots of what each PR claimed; no side-by-side with the reference. Final acceptance: not started. Native Windows/Tauri visual verification: none (V-items open); this audit adds none.

## 5. Uncertainties (NOT VERIFIED)
Preview 16 built from 3dfb0f15; origin commit of `--content-max`; Windows font metrics (Arabic rendered here with DejaVu/Unifont, not Segoe UI); the Codex PNG/PDF reference images themselves were not inspected, reference geometry came from the lab HTML run in Playwright; R4 prototype geometry not measured (it is the production bundle plus CSS); production tables measured with 2-row mock data; real-backend and native behaviour untested.

## 6. Owner decision needed (one package; not an approval of anything)
Recommendation for review: make a side-docked calculator the default (bottom and floating as options) and remove the 72rem cap for operational screens, with measurable gates (see ACCEPTANCE-GATES-AND-DOD.md). Adding geometry gates to CI touches protected files and needs the owner's explicit instruction. Until decided, the lead recommends not merging discretionary UI/UX changes that could invalidate this audit's evidence (a recommendation, not an owner-established freeze).
