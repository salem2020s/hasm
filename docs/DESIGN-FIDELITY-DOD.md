# Design Fidelity: permanent UI/UX Definition of Done (BINDING; owner directive 2026-12-05, D-445, D-446, D-447)

Authority: `CLAUDE.md` section "Permanent Design Fidelity Governance and Codex independence" and `docs/CLAUDE-OPERATIONS-REFERENCE.md` section 4. This document is the operational checklist of that section; where they differ, `CLAUDE.md` wins. It replaces the proposal `docs/QA/design-fidelity-audit/ACCEPTANCE-GATES-AND-DOD.md`, which stays as audit input. The audit findings DF-01..DF-09 are in `docs/QA/design-fidelity-audit/TRACEABILITY-MATRIX.md`; the ordered correction plan is `docs/QA/design-fidelity-audit/REMEDIATION-BACKLOG.md`.

Principles: the approved designs (Codex Revision 3, 4 and applicable 5: documents, prototypes, reference screenshots, checklists, acceptance criteria) are binding requirements. Codex is not an approval authority and no PR waits for Codex or for routine owner approval. A documented deviation is not an accepted deviation. Green CI and successfully generated screenshots are not proof of fidelity. Accounting, security, authorization, accessibility, localization and data integrity are always preserved.

Note on numbers: the owner directive fixes the principles and the calculator/width decisions; numeric thresholds in the gates below (for example the 0.95 utilisation ratio in G3 and the field-size class px ranges in G6) are TEAM DEFAULTS chosen from the audit measurements and the references, adjustable by a recorded decision, never to make a failing test pass.

## 1. Applicability
Every PR that changes a visible screen, layout, component, token, workspace tool (navigation, calculator, Learning Mode, Information Panel, assistant) or UI string. A PR with no visible effect states "no UI effect" with its reason. Where a PR cannot meet a gate it is not merged; the requirement is either corrected or carried in a tracker row naming the slice that implements it.

## 2. Gates G1 to G8
Measured with `getBoundingClientRect` (or an equivalent deterministic measurement) at 1920x1080, 1366x768 and 960x600; Arabic RTL and English LTR; tool states: no tools, calculator open, calculator + Learning Mode + Information Panel (and navigation expanded/collapsed as the screen allows).

| Gate | Assertion |
|---|---|
| G1 Reference parity | An approved reference image and the production screenshot of the same screen, viewport, state and locale are committed or attached side by side; the reviewer records the differences with numbers (px, ratios). Material differences are corrected, not documented away. |
| G2 Calculator placement | Default placement is the compact side dock in the inline-end tool column when the workspace allows (D-446); floating is preserved; bottom docking is an optional placement, never the default; the user can switch placements and calculator state is preserved. Fully inside its region (no clipping), mirrored in RTL, all essential controls visible, no excessive empty space or needless displacement of business forms; exact decimal arithmetic and explicit safe insertion preserved. |
| G3 Workspace utilisation | Operational screens (journal entries, invoices and commercial documents, inventory, accounting tables, reports) use the available workspace: content width / available width >= 0.95 (D-447; the universal 72rem cap is removed for them). Simple settings pages, dialogs and forms keep appropriate bounded widths. Unused horizontal px are reported. |
| G4 Editing visibility | At every viewport and tool state, at least one editable business row (for example a journal line), the primary action and the action bar are fully visible without scrolling; no region covers content. |
| G5 Reflow | No page-level horizontal scroll, no clipping, no unintended overlap, no fixed minimum width exceeding the viewport; tables stay readable. |
| G6 Semantic field widths | Wider workspace never stretches every input: date/code fields XS/S, names M/L, descriptions fluid; asserted per field role in px ranges; every `Field` on operational screens has a role or a recorded exception. |
| G7 Combined states | Navigation, calculator, Learning Mode and Information Panel are usable together and adapt; unsaved input, selection, filters and focus are preserved; RTL/LTR behave the same. |
| G8 Separation of evidence | The PR and review record list source-level, browser (mock), real-backend and native Windows/Tauri evidence separately. Native acceptance is never claimed without native evidence; a claim without evidence is NOT VERIFIED. |

Automation: geometry and visual-regression assertions for G2 to G7 run in GitHub Actions through the CI change-control process (owner instruction recorded in `docs/INTEGRATION-STATUS.md`, OWNER-2026-12-05-DESIGN-FIDELITY; each such PR independently reviewed). Until a gate runs in CI, the PR runs the measurement locally and reports the numbers; the missing automation is a tracked gap, not a pass. Baselines represent the approved design and an independently verified implementation: they are never created or updated merely to make a failing test pass; tolerances cover platform rendering differences only.

## 3. Definition of Done for an applicable UI PR
1. The requirement IDs the PR implements are listed with their source (document, page or line, reference image); deferred requirements have a tracker row naming the implementing slice.
2. Before any UI work the implementer personally inspected the applicable references and acceptance criteria (not only their summaries).
3. The requirement traceability checklist (section 4) is complete.
4. Gates G1 to G8 pass for the touched screens with measured numbers in the PR body, not only "screenshot captured".
5. Evidence in the layout of section 5, AR and EN, three viewports, relevant tool states.
6. Functional, accessibility (WCAG 2.2 AA), state-preservation and regression tests pass; the whole Playwright smoke suite, typecheck, production build, `tools/verify/check-qa.js` and the Tauri compile check pass.
7. The independent Claude reviewer personally opened the approved references and the production screenshots, rechecked the measurements and recorded the Design fidelity section of `docs/review-records/TEMPLATE.md`. A review without that inspection is recorded "functional-only" and the design gate stays OPEN: the PR is not merged as design-complete.
8. Conflicts between approved references were reported once to the owner before implementation; explicit owner decisions supersede earlier documents, which are then reconciled in the same PR.
9. Autonomous merge when all of the above and the exact-head CI gates hold and no blocking finding remains. Merged and green never means "reference parity" by themselves: progress is counted in genuinely implemented and verified requirements, not in PR numbers.

## 4. Requirement traceability checklist (template; copy into the PR body)
| Req ID | Source (doc, section/line, reference image) | Requirement (measurable) | Implemented in (file:line) | Test / measurement | Result (value vs target) | Status: DONE / DEFERRED (tracker row) / N/A (reason) |
|---|---|---|---|---|---|---|

Rules: one row per approved requirement touched, including requirements the PR does not satisfy (status DEFERRED with the tracker row or OPEN). "Existing architecture" is not a reason for N/A.

## 5. Evidence layout
Committed under `docs/QA/evidence/<pr-or-slice>/` (or attached to the PR when size forbids; the record then gives the path or artifact name):
- `reference/<screen>-<locale>-<WxH>-<state>.png`: the approved reference (cropped or rendered from the approved package at the same viewport and state).
- `production/<screen>-<locale>-<WxH>-<state>.png`: the production screenshot of the PR head.
- `side-by-side/<screen>-<locale>-<WxH>-<state>.png`: both images next to each other (or a diff overlay) with the differing measures annotated.
- `measurements/<screen>.csv|md`: measured values per gate (element, viewport, locale, state, measured, target, pass).
- States: `closed`, `calc`, `calc+learning+info`; locales `en`, `ar`; viewports `1920x1080`, `1366x768`, `960x600`.
- Evidence of different layers is kept in separate folders or tables: `source/`, `browser-mock/`, `real-backend/`, `native/` (G8).

## 6. Owner decisions embedded in the gates
- D-446 (calculator), D-447 (operational workspace width): see `docs/DECISIONS.md` and the owner-decision register (`docs/INTEGRATION-STATUS.md`, OWNER-2026-12-05-DESIGN-FIDELITY). Earlier text (`docs/UI-UX-DESIGN-SPECIFICATION-v1.0.md` section 2 "bottom region = Calculator and Widgets", the `--content-max` 72rem cap on every screen) is superseded as stated there.
- Escalation to the owner only for material conflicts with approved business requirements, accounting correctness, security, data integrity or genuinely ambiguous decisions.
