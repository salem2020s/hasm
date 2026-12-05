# Design fidelity audit: root-cause analysis (agent A, documents and source)

Evidence ids (DF-nn, REQ-*) refer to `TRACEABILITY-MATRIX.md` in this directory. Source lines hold at `3dfb0f15` and at main `0f5c9bb5` (no diff in the files concerned). Labels: FACT = read in a document, source or GitHub; INFERENCE = reasoning from facts; NOT VERIFIED = not checked.

## Q1. Why is the calculator docked full-width at the bottom?

| # | Finding | Evidence | Label |
|---|---|---|---|
| 1 | The calculator was placed in the bottom region BEFORE the Codex reference existed, because that region was unused: "a calculator in the `bottom` workspace region (the `secondary` region is Learning Mode ...; the bottom region was free)". | D-291 (W2-S5), `docs/DECISIONS.md:278`; D-307 `:294` shares the region with Widgets | FACT |
| 2 | When the R3 reference was adopted (D-362), the team-written v1.0 spec mapped reference components onto existing code and assigned "bottom region = Calculator and Widgets". The calculator requirement itself only says "floating and docked modes", so the side default of the reference was lost in translation. | `docs/UI-UX-DESIGN-SPECIFICATION-v1.0.md:18`, `:56` | FACT |
| 3 | The region is the full width because the sticky footer sits outside `.workspace-row` and spans the main column plus the secondary panel; the calculator inside is capped at 48rem, so the remainder is empty. This is the same geometry as the R3 bottom-dock OPTION (`#bottomDock grid-column:2/4`, `.calcbox max-width:760px`), but R3 used it only on request. | `ui/WorkspaceFrame.tsx:232-239`, `web/app.css:493`, `web/app.css:584`; `R3/adaptive.css` line 8 | FACT |
| 4 | The R4 package (Codex) listed "docked/floating Calculator" as already implemented and told implementers to keep the bottom-region height cap, so the R4 tracker classified it as AI (already done). | `revision-4/IMPLEMENTATION-CHECKLIST.md:10`, `specification/design.md:28`, R4 tracker `:57` | FACT |

## Q2. Why was side docking omitted?

| # | Finding | Evidence | Label |
|---|---|---|---|
| 1 | Circular deferral. UI slice 2 (#416) put "floating / side-docked calculator" out of scope because it "needs a calculator redesign". UI slice 5 (#423, the redesign) then dropped the "Side dock/Bottom dock" switch because "HASM keeps the bottom region and the secondary region as separate, already approved regions (slice 2)". Each slice justified the omission by pointing at the other one. | `docs/UI-SLICE-2-ADAPTIVE-WORKSPACE.md:24`, `:42`; `docs/UI-SLICE-5-CALCULATOR.md:37` | FACT |
| 2 | No owner decision found by search authorises the omission (the owner-approved plan D-285, `docs/WORKSPACE-AND-LEARNING-PLAN.md:32,63`, lists an optional bottom panel widget area and the calculator as a widget, but no bottom-only placement or side-dock omission). `hasm-query decisions` for calculator, dock, bottom region and floating returns D-291, D-307, D-309, D-381, D-393, D-428 and D-373 (D-373 rejects a side dock for the TOUR CARD, not for the calculator). No owner-register row mentions side dock. The deviation was recorded only inside the PR's slice document, as the CLAUDE.md UI rule asks ("documented and justified in the PR"). It was never escalated as a conflict with the reference. | `docs/DECISIONS.md`, `docs/INTEGRATION-STATUS.md` (grep: 0 hits for side dock, Side dock or tool column) | FACT |
| 3 | Floating was then limited to editors wide enough for the journal grid plus the float reserve (about 1432 px of editor, about 1672 px of window; see DF-02). Floating is therefore unavailable at 1366x768 and 960x600. Review 2 of #423 noted "the owner should be aware that 1366x768 with the full sidebar is docked only". No owner notice is recorded. | `web/calculator/calcWindow.tsx:27,50-52`; `docs/review-records/PR-423-review-2.md` | FACT |
| 4 | The references disagree: R3 and the R5 lab put the calculator in the side tool column, while R4 keeps the production bottom dock. D-380 (1) says R3 lab material is "not a source of requirements by itself", so implementers could treat the side default as optional. | REQ-CALC-2..5 | FACT (conflict), INFERENCE (effect) |

## Q3. Why does `--content-max` stay 72rem?

| # | Finding | Evidence | Label |
|---|---|---|---|
| 1 | The audit backlog (F-001) asked to "decide centred versus fluid and record it". D-330 (#374, merged 2026-12-02 03:02 UTC, `6e7a8134`) chose CENTRED and kept the 72rem cap. The only alternative it records as rejected is "start-aligned with a wider cap". The audit's fluid option is not evaluated in the record. | `docs/QA/UI-AUDIT-BACKLOG.md:93`; `docs/DECISIONS.md:317` | FACT |
| 2 | D-330 is a team decision under D-048 that was taken before or alongside D-362. Neither the v1.0 spec (§3 "actual available width"), R4 (`design.md:28` "Use available content width") nor the owner's R4 instruction ("avoid unnecessary fixed widths") led anyone to revisit it. No tracker row names `content-max`. | REQ-WIDTH-1..3; trackers (0 grep hits) | FACT |
| 3 | The R4 lab built its "after" images on the production bundle, so they show the same 72rem centred column (`evidence/en-1920-closed-after.png`; `current-head.csv` 1920 rows identical for closed and combined). Anyone comparing against R4 evidence sees a match. R3 (`.content` without max-width) and the R5 lab (1,561 px main column at 1920) do not have the cap. | REQ-WIDTH-4, REQ-WIDTH-5 | FACT |
| 4 | PR #447 evidence shows the cap without naming it: at 1920x1080 every journal width is identical across closed, calculator, learning and combined states (date 168, description 638). No reviewer remarked on this. | `R4-1-EVIDENCE.md:9-12,21-24` | FACT |
| 5 | When `--content-max` was introduced is NOT VERIFIED: it predates the shallow clone boundary (`git blame` shows boundary commit `039d0ec21`). | git | NOT VERIFIED |

## Q4. Why don't operational screens use the available workspace?

| # | Cause | Evidence | Label |
|---|---|---|---|
| 1 | The global 72rem cap applies to every screen (Q3). | `web/app.css:323` | FACT |
| 2 | Tool placement is height-based. The bottom region takes up to 34vh, about 204 px at 600 px height. The adaptive engine decides only on width, and the bottom region "never changes the nav/panel decision". At 960x600 with the calculator open, 0 of 2 journal lines are fully visible. | `web/app.css:493`; `ui/adaptiveLayout.ts:13-24`; `UI-SLICE-2-ADAPTIVE-WORKSPACE.md:32`; `R4-1-EVIDENCE.md:18,30` | FACT |
| 3 | Forms without size roles use equal 14rem auto-fit tracks, so short values get wide boxes and long values get narrow ones. Only 71 of 379 `<Field>` openings have a role. | `web/app.css:133`; count in matrix DF-05 | FACT |
| 4 | Tables are fixed-minimum (`.jrn-grid` 52rem) with no container reflow, and table bodies cap at `min(65vh, 40rem)`. | `web/app.css:431`, `:704` | FACT (rendered impact: agent B) |
| 5 | The approved R4 screen-space target (960x600 combined header 134/138 px) was recorded as NOT MET, and R4-1 still merged. The merge gate's "approved scope complete" was read as the pilot scope. | D-381 (b), R4 tracker `:11`, `R4-1-EVIDENCE.md:37` | FACT |

## Systemic root causes

| RC | Description | Affected DF |
|---|---|---|
| RC-1 Reference translated into requirements by mapping onto existing code | v1.0 §2 maps reference components to pre-existing regions ("bottom region = Calculator"). Requirement text was abstracted ("docked") and lost the reference's placement and geometry. | DF-01, DF-02, DF-04 |
| RC-2 Conflicting references with no conflict resolution | R3 and R5 (side, fluid) disagree with R4 (bottom, capped evidence). D-380 demotes R3 lab material. CLAUDE.md requires conflicts to be reported, but none was raised to the owner. | DF-01, DF-03 |
| RC-3 Deviations recorded locally, never escalated | Slice documents list deviations, and reviewers accept them as documented. The tracker classifies them as AI. The owner never sees a consolidated deviation list. | DF-01, DF-02, DF-06, DF-09 |
| RC-4 Acceptance criteria are functional and per-PR, not fidelity-based | No criterion covers width utilisation, side-dock availability or rows visible with tools open. The R4 numeric targets exist but were allowed to stay NOT MET at merge. | DF-03, DF-04, DF-05 |
| RC-5 Geometry tests exist but are not gates | `e2e-qa` specs run only through `qa:screens`, not in any workflow. One spec (`calculator.spec.ts:55`) asserts that floating is unavailable at 1366/960 (conditional float). | DF-08 |
| RC-6 Visual review compares against the PR's intent | Reviewers open screenshots to confirm the stated behaviour, not to compare them side by side with the reference (see `REVIEW-QUALITY-ASSESSMENT.md`). | all |

## Corrective actions (proposed; owner items marked)

1. OWNER DECISION, consolidated: (a) the calculator's default placement is a side dock in the inline-end tool column (R3/R5), with bottom and float as options, superseding the R4 Preserve row; (b) remove the global 72rem cap for operational screens and keep a reading-width cap only for prose. Record both in the owner-decision register and DECISIONS.
2. Add tracker rows DF-01..DF-07 to the R4 tracker (or a fidelity tracker) with states covering design approval, implementation, merge, activation, visual verification and acceptance.
3. Add measurable acceptance: content width at least 90% of `.workspace-main` at 1920 (target to be confirmed by the owner); side dock available at 1366 and 1920 in AR and EN; at 960x600 with the calculator and panels open, at least 1 complete journal line and Save visible.
4. Gate PR (protected files, owner instruction needed): run a geometry subset of `e2e-qa` in CI as a required check.
5. Continue field-role adoption on master forms with per-screen geometry evidence. Decide or implement the journal reflow (DF-06).
6. Review practice: require a side-by-side comparison with the reference image or lab geometry in every UI review record (see `REVIEW-QUALITY-ASSESSMENT.md`).

Not claimed: no native Windows or Tauri verification was performed. No rendered measurement was made by this agent.
