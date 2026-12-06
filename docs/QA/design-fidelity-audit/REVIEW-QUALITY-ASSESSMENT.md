# Design fidelity audit: review quality assessment (agent A)

Question: did the independent reviews of the PRs that shaped the layout verify VISUAL FIDELITY to the approved references, or only function? This assessment covers the review records in `docs/review-records/` and the PR metadata from `gh api repos/salem2020s/hasm/pulls/<n>` (REST). It is an assessment of process, not of any reviewer's competence. All reviewers were separate agents (Claude Opus family), as the records state.

## Per PR

| PR (merge SHA) | Records | What was verified | Visual fidelity to the reference | Deviation handling | Gap |
|---|---|---|---|---|---|
| #374 remediation slice 1, D-330 (`6e7a8134`) | PR-374-review-1 | Byte-compared 84 screenshot pairs; opened 23 before/after images including 1920 shell screens; token use sites | Confirmed centring as intended. No comparison with a reference layout (the R3 reference was adopted the same day, D-362). | n/a | Approved keeping the 72rem cap without a criterion on width use |
| #416 UI slice 2 (`a53e35a6`) | PR-416-review-1/2/3 | Typecheck, unit, build, check-qa, `workspace.spec.ts` (30 screenshots opened), mutations, full e2e 227/227 | "layouts match the named modes, RTL mirrors correctly": checked against the PR's own modes. Review 1 Low: "deviations undocumented ... 960x600 bottom region (34vh) leaves a short editor". | Accepted "Calculator stays in the bottom region (no side/floating dock)" as an in-scope bound | Short-editor observation downgraded to Low; no escalation |
| #423 UI slice 5 (`1af686b1`) | PR-423-review-1..4 | Very thorough FUNCTIONAL review: engine property tests, mutations, Chromium probes, no-cover geometry, focus, RTL, 4 rounds, H/M findings fixed | Prompt said the review was "against the Codex Revision 3 package (utility.js, ... screenshots)". Findings focus on float overlap. The "No Side dock/Bottom dock switch" deviation (`UI-SLICE-5-CALCULATOR.md:37`) is never challenged. Review 2: docked-only at 1366 is "acceptable conditional availability ... the owner should be aware". | Accepted the deviation; the owner-awareness note was not turned into a register item | Reference interaction (side dock default) not verified; owner notice not raised |
| #443 R4 package (`b2b8965a`) | PR-443-review-1/2 | Archive integrity, scope, README claims, secrets | "visual content of the 55 PNGs and 4-page PDF was not inspected" (NOT VERIFIED, stated) | n/a | The R4 evidence that silently kept 72rem was never examined |
| #446 R4 tracker (`2290ff8a`) | PR-446-review-1/2 | Classification of 15 rows, spot-check of 8 evidence claims in code | Not in scope ("the package's own geometry/QA results (not rerun)") | Accepted R4-F04 "Calculator dock = AI" | Tracker took the R4 Preserve row at face value |
| #447 R4-1 field roles (`00a0f54c`) | PR-447-review-1/2 | Full tests, re-measurement, phone layout, 62 QA specs, evidence honesty | Best fidelity check found: numeric targets of REGRESSION-SPEC re-measured. 1366 met; 960 combined NOT MET was required to be stated honestly (M2). | NOT MET recorded as a follow-up, merged | Did not notice that the 1920 numbers were identical across all tool states (72rem cap). An unmet approved acceptance target did not block the merge. |
| #504 tracker reconciliation (`1ba50d3c`) | PR-504-review | Every PR number, merge time and SHA checked against GitHub | Not in scope | n/a | Reconciles merge state, not fidelity. "Merged" is easily read as "done". |

## Cross-cutting assessment

| Aspect | Finding | Evidence |
|---|---|---|
| Function vs fidelity | Reviews were strong on function, accessibility, state preservation and mutation testing. Visual checks confirmed the PR's stated intent. None compared production side by side with the R3/R5 reference images or lab geometry. | records above |
| Deviation authority | Deviations were accepted once documented in the slice document. CLAUDE.md asks for "documented and justified in the PR", and reviewers did not test whether a justification was circular (#416 and #423, see ROOT-CAUSE Q2). | `UI-SLICE-2...:42`, `UI-SLICE-5...:37` |
| Acceptance targets | Approved numeric targets (R4 REGRESSION-SPEC) were treated as goals that may stay NOT MET, not as merge blockers. Each NOT MET was recorded honestly. | D-381 (b); R4 tracker `:11` |
| Tracker semantics | The R4 tracker has separate columns for implemented, activated, independent review and final acceptance, and every final acceptance is "no". The R5 tracker says "NOT implemented and NOT production-ready". The trackers did not hide the state, but they had no rows for the layout differences in this audit. | R4 tracker `:9-22`; R5 tracker `:5` |
| Native platform | No record claims native Windows/WebView2 rendering. Tauri `cargo check` and WebView2 are listed as NOT VERIFIED in #416 and #423. | records |

## State definitions used (to keep them distinct)

| State | Meaning | Present for the audited areas? |
|---|---|---|
| Design approval | Owner approved a reference or direction (D-362, D-380, REVISION-5) | yes, but the references conflict on calculator placement and width |
| Implementation | Code exists on a branch | yes |
| Merge | On `main` (merge SHA above) | yes |
| Activation | Reachable by users without a flag | yes (calculator via View menu, cap always on) |
| Visual verification | Rendered result compared with the approved reference | NO for calculator placement and content width; partial (numeric) for field roles |
| Final acceptance | R4-8 / R5-S8 release acceptance incl. real backend, native Tauri, operator timings | NOT STARTED for all |

## Recommendations for review practice

1. A UI review record states which reference image or lab geometry it compared, at which size and locale, and lists every visible difference as a finding (fixed, or deviation with an owner decision id).
2. A deviation justified only by another slice's scope is a Medium finding until an owner or register decision exists.
3. An approved numeric acceptance target that is NOT MET blocks completion of that item. Merging a pilot is allowed only if the tracker row stays open and a follow-up is scheduled.
4. Reviewers check width and height utilisation explicitly at 1920x1080, with the share of `.workspace-main` used by content, and at 960x600 with tools combined, counting visible business rows.
