# Design fidelity remediation roadmap (RM-1 .. RM-10)

Status: PLAN ONLY (docs). Nothing in this file is implemented, merged, verified or accepted. Every row of the tracker in section 9 is OUTSTANDING. Written 2026-12-05 against `origin/main` `75776a3d1` (merge of PR 533, the audit).

Inputs: `AUDIT-REPORT.md`, `TRACEABILITY-MATRIX.md` (REQ-*, DF-01..DF-09), `ROOT-CAUSE-ANALYSIS.md` (RC-1..RC-6), `RENDERED-GEOMETRY-EVIDENCE.md`, `REMEDIATION-BACKLOG.md`, `ACCEPTANCE-GATES-AND-DOD.md` (gates G1..G8) in this directory; the Revision 4 and 5 trackers and checklists under `docs/QA/design-enhancement/`; the owner decisions of 2026-12-05 as written in the CLAUDE.md section "Permanent Design Fidelity Governance and Codex independence" on branch `docs/design-fidelity-governance` (open PR 534, NOT merged when this was written; D-445 governance, D-446 calculator, D-447 workspace). Paths: `ui/` = `src/frontend/packages/ui/src/`, `web/` = `src/frontend/apps/web/src/`, `qa/` = `src/frontend/e2e-qa/`.

Owner priority order (binding for sequencing): (1) governance and review enforcement, (2) shared workspace width policies and adaptive layout, (3) compact calculator placement, (4) journal entry editor usability, (5) semantic field sizing across eligible screens, (6) remaining approved Revision 3/4/5 discrepancies, (7) comprehensive regression and a new internal Windows preview. The CI geometry gate is placed right after governance so that every later UI slice is gated by it.

## 1. Preconditions found while planning (must be closed by RM-1; not decided here)

| # | Precondition | Evidence | Effect |
|---|---|---|---|
| P-1 | PR 534 (governance section in CLAUDE.md) is open. CLAUDE.md is protected: merge needs the explicit owner instruction recorded in the same conversation. | `gh api .../pulls` 2026-12-05: 534 open | Until merged, the D-446/D-447 text is binding only through the owner's instruction, not through CLAUDE.md on `main`. |
| P-2 | D-445, D-446, D-447 are cited by the governance text but have no row in `docs/DECISIONS.md` on `main` or on the governance branch (the branch changes CLAUDE.md only). | `grep D-44[5-7] docs/DECISIONS.md`: 0 hits | RM-1 records them once. |
| P-3 | The governance text says the owner instruction for CI geometry gates is "recorded in `docs/INTEGRATION-STATUS.md`". No such row exists on `main` or on the governance branch (only OWNER-2026-12-05-SESSION-DIRECTIVES, which does not mention CI gates). | grep of `docs/INTEGRATION-STATUS.md` | RM-2 (protected files) must not start before the owner instruction is recorded as an owner-register row. If the lead cannot record it from the owner's own words, RM-2 is BLOCKED and reported once. |
| P-4 | `docs/DESIGN-FIDELITY-DOD.md` is named as the Definition of Done but does not exist. | `ls` | RM-1 creates it from `ACCEPTANCE-GATES-AND-DOD.md` (G1..G8) plus the governance text. |
| P-5 | Trackers are partly stale: R5-3b refresh bindings (PRs 517, 518, 524, 526), R5-3c (516), R5-4a reduced (511), R5-B7 (506), R4 field-role batches 1..3 (512, 513, 519) and `Field` moved to `ui/Field.tsx` (523) merged after the 2026-12-05 reconciliation. | REST PR list | RM-1 reconciles the tracker rows; section 9 below is written against these merges. |

## 2. Reference geometry used for acceptance (Codex labs; untrusted data)

Method: both archives verified with `sha256sum -c` (`HASM-Workspace-Enhancement.zip: OK`, `HASM-Revision-5.zip: OK`), extracted into a fresh scratch directory outside the repository, read as text only with `python3 -I` (no script of the package was executed; rendered numbers are the audit's `RENDERED-GEOMETRY-EVIDENCE.md` section 4).

| Ref id | Source (archive path) | Value | Used by |
|---|---|---|---|
| RG-1 | R3 `revision3/adaptive.css` `#app` | grid `var(--navw) minmax(0,1fr) var(--railw)`; nav 182 / 56 px; `.content{padding:18px 20px;min-width:0}`: no max-width | RM-3 |
| RG-2 | R3 `revision3/adaptive.js` `defaults`, `layout()` | rail width default 320; with calculator side-docked `max(240, min(320, w - nav - 560))`; nav compacts when `w - rail - 182 < 620`; rail becomes a drawer when `w - nav - rail < 560`; bottom dock only when `prefs.bottom` (default false); `bottomSize` 200 | RM-4, RM-5 |
| RG-3 | R3 `adaptive.css` `.calcbox`, `.floating .calcbox` | side `max-width:320px`; floating `width:min(264px,100%)`; bottom option `#bottomDock{grid-column:2/4;max-height:34vh}`, `.calcbox{max-width:760px}`, two-column body `1fr 1.4fr` | RM-5 |
| RG-4 | R3 `adaptive.css` `.toolsection:has(+ #calcBay)` | tool sections above the calculator capped at `28vh`, scroll inside | RM-4, RM-5 |
| RG-5 | R3 `adaptive.css` `@container work (max-width:850px)` | journal lines become card rows: `tr{display:grid;grid-template-columns:repeat(3,minmax(0,1fr))}`, labels from `data-label`, thead visually hidden; 851..1020 px: `table{min-width:815px}`, amount cells `min-width:164px`; at <= 1080 px fields `repeat(auto-fit,minmax(150px,1fr))` | RM-6 |
| RG-6 | R5 `Lab/lab.css` `.workspace` | `154px minmax(0,1fr) 205px` (tool column 205); <= 1150 px: `128px minmax(0,1fr) 170px`; `@media (min-width:761px) and (max-height:680px)`: compact tool panels (key min-height 28 px, gap 3 px) | RM-4, RM-5 |
| RG-7 | Rendered R3 (audit R1) | calculator side rail 320 px, box 303x377 at x 1609 (EN 1920), x 8 (AR); main column 1738 / 1418 (with rail) at 1920, 1184 / 864 at 1366, 778 / 584 (nav 56) at 960 | RM-3, RM-5 |
| RG-8 | Rendered R5 (audit R3) | business column 1561 / 1007 / 662 px; calculator 195x249 (160x199 at 960x600) at the inline end | RM-5 |
| RG-9 | Rendered R3 bottom OPTION (audit R2) | 200 px tall; rows visible 3/3, 1/3, 0/3 at 1920/1366/960: the bottom option is not adequate at 960x600 in the reference either | RM-4 (height-aware fallback) |

Tolerances: +-2 px for layout-driven widths in Chromium/Linux; +-10% of a reference size where the lab is lighter than production (G2). Arabic text heights may differ on Windows fonts; native numbers are recorded separately (G8) and never merged with browser numbers.

## 3. Slice order and dependency graph

Shared causes first (RC-1..RC-5), page-level work after the shared mechanism exists.

```
RM-1 governance/records/DoD/trackers (docs) ─┐
                                              ├─> RM-2 CI geometry gate (PROTECTED) ─> RM-2b CSS ownership split (optional, enables parallel lanes)
                                              │                                         │
                                              │            ┌────────────────────────────┴───────────────────────────┐
                                              │   Lane A:  RM-3 width policy ─> RM-4 adaptive tool column ─> RM-5 calculator placement
                                              │   Lane B:                RM-6a journal reflow/header (after RM-3) ─> RM-6b journal combined states (after RM-5)
                                              │   Lane C:                RM-7.0 shared field guard (inside RM-3) ─> RM-7a / RM-7b / RM-7c field batches (after RM-3)
                                              │                                                       └─> RM-8a..f remaining R3/R4/R5 discrepancies
                                              └────────────────────────────────────────────────────────> RM-9 regression + RM-10 Windows preview 17
```

| Order | Slice | Priority group | Class | Depends on | Can run in parallel with |
|---|---|---|---|---|---|
| 1 | RM-1 | (1) | process, docs | none (PR 534 merge needs owner instruction) | nothing UI |
| 2 | RM-2 | (1) + CI | process, PROTECTED | RM-1, owner CI instruction row (P-3) | RM-1 follow-ups only |
| 3 | RM-2b | enabling | shared, refactor | RM-2 | none (touches `app.css` wholesale) |
| 4 | RM-3 | (2) | SHARED cause (DF-03, DF-05 stretch guard) | RM-2 (RM-2b if parallel lanes are wanted) | none on `app.css` until RM-2b |
| 5 | RM-4 | (2) | SHARED cause (DF-04 height, combined states) | RM-3 | RM-6a, RM-7a |
| 6 | RM-5 | (3) | SHARED cause (DF-01, DF-02, clipping) | RM-4 | RM-6a, RM-7b |
| 7 | RM-6a | (4) | page-level (DF-06, REQ-JRN-1/3) | RM-3 | RM-4, RM-5, RM-7x |
| 8 | RM-6b | (4) | page-level (DF-04 journal, R4-F05 960 combined) | RM-5, RM-6a | RM-7x |
| 9 | RM-7a/b/c | (5) | page-level batches (DF-05) | RM-3 | each other (disjoint pages), lane A/B |
| 10 | RM-8a..f | (6) | page-level + feature remainders | listed per sub-slice | per file map |
| 11 | RM-9 | (7) | regression, acceptance evidence | RM-3..RM-8 merged | none |
| 12 | RM-10 | (7) | packaging, native evidence | RM-9, merge cutoff | none |

## 4. File-conflict map (at most 3 concurrent agents including the lead; no two concurrent slices touch one file)

`app.css` (867 lines) is the hot file: the width rule (`:323`), journal grid (`:431`), workspace regions (`:483-498`), calculator (`:584`), `.fields` (`:133`), table cap (`:704`) and field roles (`:757-765`) all live in it. Without RM-2b every slice that edits `app.css` is serialized. With RM-2b the blocks move into owned files and lanes A, B and C can run together.

| File | RM-1 | RM-2 | RM-2b | RM-3 | RM-4 | RM-5 | RM-6a | RM-6b | RM-7a | RM-7b | RM-7c | RM-8x |
|---|---|---|---|---|---|---|---|---|---|---|---|---|
| CLAUDE.md, `docs/DECISIONS.md`, `docs/INTEGRATION-STATUS.md`, `docs/DESIGN-FIDELITY-DOD.md` (new), `docs/review-records/TEMPLATE.md`, R4/R5 trackers | X | | | d | d | d | d | d | d | d | d | d |
| `.github/workflows/frontend.yml` (+ `-selfhosted.yml`), `.github/required-checks.json`, `tools/verify/check-docs.js` (`wfOf`), `tools/verify/check-review-record.js`, `src/frontend/playwright.geometry.config.ts` (new), `src/frontend/package.json` (script) | | X | | | | | | | | | | |
| `src/frontend/e2e-geometry/**` (new: specs, `known-gaps.json`, helpers) | | X (harness + spec per DF) | | own spec `width.spec.ts` | `adaptive.spec.ts` | `calculator.spec.ts` | `journal.spec.ts` | `journal.spec.ts` | `fields-a.spec.ts` | `fields-b.spec.ts` | `fields-c.spec.ts` | own spec |
| `web/app.css` | | | X | X (`:323`, `:133`) | X (`:483-498`) | X (`:578-590`) | X (`:425-436`) | | X (`:757-765` once, RM-7.0) | | | |
| after RM-2b: `web/styles/workspace.css` / `calculator.css` / `journal.css` / `fields.css` / `width.css` (new) | | | X | width.css, fields.css (guard) | workspace.css | calculator.css | journal.css | journal.css | fields.css | | | |
| `ui/tokens.css` | | | | X (`--content-max` split) | | X (calculator tokens) | | | | | | |
| `web/App.tsx` (route table, `<main id="content">` `:316`) | | | | X | | | | | | | | |
| `ui/adaptiveLayout.ts` (+ test) | | | | | X | | | | | | | |
| `ui/WorkspaceFrame.tsx`, `ui/WorkspaceLayout.tsx` | | | | | X | X (after RM-4) | | | | | | |
| `web/widgets/BottomPanels.tsx`, `web/calculator/*.tsx` | | | | | | X | | | | | | |
| `web/pages/Journal.tsx` (+ journal tests) | | | | | | | X | X | | | | |
| `ui/Field.tsx`, `ui/fieldSizing.ts`, `web/components.tsx` | | | | | | | | | X (eligibility test only) | | | |
| page files of RM-7a / 7b / 7c (section 5) | | | | | | | | | X | X | X | |

d = the slice's own tracker row and review record only (append-only rows; conflicts are resolved by merging `main`, never by rewriting another slice's row). `qa/calculator.spec.ts:55` (asserts floating is unavailable at 1366/960) is changed only by RM-5. `qa/fieldSizing.spec.ts` is changed only by RM-6a/RM-6b.

## 5. Slices

Common rules for every UI slice (RM-3 onward): one shared implementation for Web and Tauri; Arabic RTL and English LTR; viewports 1920x1080, 1366x768, 960x600; tool states S0 no tools, S1 calculator only, S2 calculator + Learning Mode + Information Panel (navigation in its adaptive mode), plus S3 bottom placement and S4 floating where the slice touches the calculator; numbers measured with `getBoundingClientRect` in the CI geometry spec of RM-2 and pasted into the PR; reference and production screenshots side by side (G1); `npm run typecheck`, `npm test`, `npm run build`, `tools/verify/check-qa.js`, the whole Playwright smoke suite (`npx playwright test`), the Tauri compile check (`desktop.yml`) and the new geometry check green on the exact head; the full `qa:screens` run locally for the touched screens. Review: independent Claude reviewer (separate session, full diff against `origin/main`) who opens the R3/R5 lab references (section 2) and the reference PNGs of the R4/R5 packages and the production screenshots personally, reruns the geometry spec, and fills the design-fidelity section of the review record; a review without it is recorded as functional-only and the slice does not merge. Opus for RM-2, RM-4, RM-5 (architecture/CI); Sonnet allowed for RM-7x batches with an Opus spot review of one batch.

Effort: S = up to half a day of one agent, M = one day, L = two days or more (estimates, not commitments).

### RM-1 Governance enforcement, decision records, DoD, tracker rows (priority 1; docs only)
- Scope: merge PR 534 on the owner's explicit instruction (CLAUDE.md is protected); record D-445, D-446, D-447 once in `docs/DECISIONS.md` and as owner-register rows in `docs/INTEGRATION-STATUS.md`, including the owner's CI-gate instruction (P-3) in the owner's words or marked "as reported by the lead"; create `docs/DESIGN-FIDELITY-DOD.md` (G1..G8, the evidence list of the governance text, the separation of source / browser-mock / real-backend / native evidence, the rule that `known-gaps.json` of RM-2 may only shrink); add a mandatory "Design fidelity" section to `docs/review-records/TEMPLATE.md` (references opened with paths, image pairs, measured numbers, verdict PASS / FUNCTIONAL-ONLY / REQUEST CHANGES); add tracker rows DF-01..DF-09 and RM-1..RM-10 to a fidelity section of the R4 tracker and reconcile P-5; mark R4-F05 "960x600 combined NOT MET" as OPEN (DF-09); reconcile the superseded "Preserve: docked/floating Calculator" R4 row and the v1.0 spec mapping "bottom region = Calculator" (`UI-UX-DESIGN-SPECIFICATION-v1.0.md:18`) by an explicit "superseded by D-446" note (the spec is not rewritten; the decision supersedes it).
- Closes: DF-09; RC-2, RC-3, RC-6 (process); backlog items 1, 2, 11.
- Classification: shared (process).
- Acceptance: rows exist and agree with GitHub; template section present; `check-docs`, `check-qa`, `scan-secrets` green; no requirement text invented (every new row cites its source line).
- Tests: docs checks only. Review: independent full-diff review (CLAUDE.md change: owner instruction recorded).
- Effort: S. Risks: owner instruction for PR 534 / CI gate not obtainable in this session (then RM-2 BLOCKED, RM-3 may still proceed with the local geometry spec run and recorded numbers, but the gate is not CI-enforced: report it).

### RM-2 CI geometry and fidelity gate (priority 1; PROTECTED files; independent Opus review)
- Scope: a new Playwright project `src/frontend/playwright.geometry.config.ts` (same deterministic settings as `playwright.qa.config.ts`: built bundle, `vite preview`, `MockApi`, fixed clock, DPR 1, reduced motion) and specs in `src/frontend/e2e-geometry/` measuring G2..G7 for the journal, one list screen (chart of accounts), one commercial document and one settings page, AR and EN, three viewports, states S0..S2. A new CI job `ui-geometry` in `frontend.yml` and its self-hosted twin, listed in `.github/required-checks.json` with the frontend paths, and its name added to the `wfOf` map of `tools/verify/check-docs.js` (otherwise check-docs requires the job in `verification.yml`). Known open gaps are expressed as `test.fail()` with the DF id, listed in `e2e-geometry/known-gaps.json`; Playwright fails a `test.fail()` that unexpectedly passes, so a fixing slice must remove its entry (the list can only shrink; a check in `tools/verify/` rejects additions unless the PR carries the owner label). Visual comparison: reference/production image pairs are produced as a CI artifact; pixel baselines are NOT introduced in this slice (they are created only in RM-9 from an independently verified implementation, never to make a failing test pass). `tools/verify/check-review-record.js` gains a check that a UI PR's review record has a non-empty Design fidelity section.
- Initial `known-gaps.json` (each a DF-tagged expected failure): DF-01 side dock absent; DF-02 float unavailable at 1366; DF-03 operational content < 0.95 of available at 1920; DF-04 0 journal lines at 960x600 S1/S2; DF-05 unroled fields on eligible screens; DF-06 lines grid fixed 52rem; calculator box clipped (fact 2). Assertions that already hold (no horizontal page scroll, Save visible in S0 at every size, no region overlap) are hard assertions from day one.
- Closes: DF-08; RC-5; backlog item 10. Classification: shared (CI).
- Acceptance: job runs on a PR touching `src/frontend/**`, reports the DF expected failures as expected, total runtime recorded against `docs/CI-BASELINE.md` (target: under 10 minutes on the hosted runner); `verify-head.js` lists `ui-geometry` as required on frontend paths; a deliberately broken commit (cap re-added on a fixed screen) turns the job red in a throwaway PR recorded in the review.
- Tests: the specs themselves; a unit test for the known-gaps shrink check in `tools/verify/tests/`.
- Review: independent Opus review of the full diff; never-self-merged list applies (owner instruction for `required-checks.json`, `tools/verify/**`, label `ci-change-approved`).
- Effort: L. Risks: flaky geometry on hosted runners (mitigate: fixed fonts installed in the job, DPR 1, tolerances +-2 px only for platform differences); runtime growth; Arabic font metrics differ from Windows (browser numbers are not native evidence).

### RM-2b CSS ownership split (enabling; optional)
- Scope: move, without changing a declaration or the cascade order, the blocks of `web/app.css` for width, workspace regions, calculator, journal grid and field roles into `web/styles/*.css` imported from `app.css` in the same position. Proof of equivalence: a computed-style snapshot of the geometry harness (all elements of the five blocks, both locales, three viewports) identical before and after.
- Closes: nothing (enables lanes A, B, C in parallel). Classification: shared refactor.
- Acceptance: zero geometry difference; zero computed-style difference. Effort: S. Risk: an `@import` placed after other rules changes the cascade (keep imports at the exact former position or use Vite imports in the same order); skip this slice if the lead prefers serialization.

### RM-3 Workspace width policy by screen type (priority 2; SHARED cause first)
- Scope: replace the universal `--content-max: 72rem` application (`ui/tokens.css:96`, `web/app.css:323`) by a per-route width policy: `operational` (no cap, uses the available workspace), `bounded` (settings, policies, simple forms and dialogs: a bounded width token, initially 72rem so their look does not change), `reading` (prose: a reading cap). The route table in `web/App.tsx` (`:99-144`) gains a `width` field; `<main id="content">` (`App.tsx:316`) carries `data-width-policy`; default for an unlisted route is `bounded` (fail-safe, no surprise stretching). Proposed classification (recorded as a team decision under D-048 inside D-447; the owner categories are binding, the per-route mapping is the routine part): operational = journal, cash vouchers, cash transfers, cash movement, commercial documents, stock documents, stocktakes, stock balances, negative stock, inventory items/groups/units, inventory accounting, chart of accounts, ledger reports, report center, financial statements, statement mapping, parties, party approvals, imports, history, exchange rates, pricing, taxes, branches, warehouses, cost centers, Home dashboard; bounded = company details, currencies, fiscal years, numbering, fiscal closing, approval policies, flow mode, MFA policy, cost-center policies, attachment retention, party roles, account security, profile, settings; reading = personal notes. Ambiguous rows (Home, branches/warehouses/cost centers, pricing, taxes) are listed in the PR for the reviewer. RM-7.0 shared stretch guard in the same slice: `.fields` (`app.css:133`) tracks get a maximum (`minmax(14rem, var(--field-m-max))`, start-aligned) so no unroled input stretches on an operational screen before RM-7 gives it a role.
- Closes: DF-03 (REQ-WIDTH-1..4, D-447 items cap and bounded widths); the stretch part of DF-05 (G6 guard); backlog item 5.
- Classification: shared cause.
- Files: `ui/tokens.css`, `web/app.css` (or `styles/width.css`, `styles/fields.css`), `web/App.tsx`, new `ui/widthPolicy.ts` + test (if the policy type lives in `packages/ui`), `e2e-geometry/width.spec.ts`, `known-gaps.json` (remove DF-03).
- Acceptance (G3; available = `.workspace-main` inline size when regions are active, else `.app-main`):

| Viewport | State | Operational `.content` width | Unused px beside content | Bounded `.content` |
|---|---|---|---|---|
| 1920x1080 | S0 | 1680 +-2 (= available; was 1152) | <= 2 (was 528) | <= 1152, centred (gap difference <= 1) |
| 1920x1080 | Info panel 320 open | = available (1354 at the audit's panel size) +-2 | <= 2 | <= 1152 |
| 1366x768 | S0, S2 | = available +-2 | <= 2 | = min(available, 1152) |
| 960x600 | S0, S2 | = available +-2 | <= 2 | = available |

  Ratio content/available >= 0.95 on every operational route in both locales (G3; the audit proposal of >= 0.90 is superseded by the stricter G3 value). No horizontal page scroll (G5). Field widths on the journal header at 1920 S0: date 168 +-2, branch 256 +-2 (unchanged), description Fluid <= 64rem (1024): measured and recorded, not stretched beyond the role maximum.
- Tests: unit test of the route-to-policy map (every route has a policy or gets `bounded`); `width.spec.ts` (all operational routes reachable with the mock data, AR/EN, 3 viewports, S0 and S2); existing `qa/fieldSizing.spec.ts` 1366 targets unchanged.
- Effort: M. Risks: very wide tables at 1920 become harder to scan (mitigate: tables keep column width rules; long text columns keep their own max); pages with unroled forms look different (guard above; RM-7 follows); a reviewer may classify a route differently (record the decision row, not a silent change).

### RM-4 Adaptive tool column and height-aware layout (priority 2; SHARED cause)
- Scope: extend the pure state machine `ui/adaptiveLayout.ts` and `ui/WorkspaceFrame.tsx` so the inline-end secondary region becomes a tool column that can stack the Learning/Information tabs (existing shared `Tabs`) above a docked tool bay (RG-2, RG-4): column width default 320, calculator-only width clamp `max(240, min(320, w - nav - 560))`; the folding order stays (nav compacts first, then the column becomes a drawer) with the R3 numbers (nav compacts when the editor would get < 620; column becomes a drawer when the editor would get < 560); the bottom region becomes height-aware: `computeAdaptiveLayout` receives the shell height and returns `bottom: "docked" | "folded" | "fallback-side"`, so a bottom region never leaves the editor without one business row and its action bar (RG-9). The tool bay is an empty slot in this slice (no calculator yet), so it is testable on its own with a test tool.
- Closes: DF-04 (shared part), REQ-ADAPT-1/2 (mechanism), the "tools fold or dock before the form is squeezed" part of REQ-WIDTH-1.
- Classification: shared cause.
- Files: `ui/adaptiveLayout.ts`, `ui/adaptiveLayout.test.ts`, `ui/WorkspaceFrame.tsx`, `ui/WorkspaceLayout.tsx` (region state, if the bay needs a flag), `ui/WorkspaceAdaptive.test.tsx`, workspace region CSS, `e2e-geometry/adaptive.spec.ts`, `src/frontend/e2e/workspace-regions.spec.ts` (only for new assertions; nothing removed).
- Acceptance: editor width with column open (nav mode in brackets): 1920 -> 1360 +-2 (full), 1366 -> 806 +-2 (full), 960 -> 584 +-2 (compact 56) for a 320 column, mirrored in AR (column at the left edge, x = 0 +-1); RTL/LTR symmetric within 1 px; regions pairwise non-overlapping and inside the viewport (no clipping: every region's bottom <= innerHeight); no horizontal scroll; at 960x600 with a bottom region the decision returns `fallback-side` or `folded` whenever the editor would show no complete business row; unsaved input, selection, filters and focus preserved across every toggle (existing `qa/workspace.spec.ts` cases plus the new column states).
- Tests: table-driven unit tests of `computeAdaptiveLayout` (width x height x tools grid including hysteresis); `WorkspaceAdaptive.test.tsx` keyboard and focus tests for the bay; geometry spec.
- Review: independent Opus review (architecture). Effort: L. Risks: hysteresis flapping when a scrollbar appears; Focus Mode and phone drawer rules must stay unchanged (mobile-shell contract specs in `src/frontend/e2e/mobile-*.spec.ts` must stay green).

### RM-5 Compact calculator placement: side default, floating preserved, bottom optional (priority 3; SHARED cause)
- Scope: implement D-446 (1) on top of RM-4. Lift the calculator state and placement out of `web/widgets/BottomPanels.tsx` into a placement-agnostic host (for example `web/calculator/CalculatorHost.tsx`) so the state (typed number, history, precision, insert target, focus return) survives every placement change; placements `side` (default, tool bay of RM-4), `floating`, `bottom` (option); the View menu and the calculator header offer the switch; stored device-local preference `workspace.calculator` gains `placement` (validated as untrusted input; the old `mode: "docked"` value maps to `side`, because no user ever chose "bottom" explicitly; recorded as a team decision under D-446). Compact side layout per RG-3/RG-6: box width 240..320, keypad 4 columns, compact key height at viewport height <= 680 (RG-6). Floating: re-derive `FLOAT_MIN_EDITOR_REM = 70` (`calcWindow.tsx:27`) after RM-6a removes the fixed 52rem journal minimum, so floating is available at 1366x768; at 960x600 floating may fall back to side with the existing notice. Bottom option: region height follows the calculator content (no clipping, fact 2) and its two-column body (RG-3); widgets stay in the bottom region. Exact decimal arithmetic (`decimal.ts`) and explicit insertion (`insertTarget.ts`) unchanged.
- Closes: DF-01, DF-02, calculator clipping (audit fact 2), REQ-CALC-1/3/5, D-446 (1) all sub-items; backlog items 3 and 4; changes the assertion at `qa/calculator.spec.ts:55` (floating unavailable at 1366) to the new contract with the reason recorded.
- Classification: shared cause.
- Files: `web/widgets/BottomPanels.tsx`, `web/calculator/Calculator.tsx`, `calcState.ts`, `calcWindow.tsx`, new `CalculatorHost.tsx`, `web/AppViewMenu.tsx` (placement entry, if that is where the View menu items live), calculator CSS, `ui/tokens.css` (calculator size tokens), catalogs for new strings (AR/EN), `web/calculatorSlice5.test.tsx`, `web/calculator.test.tsx`, `qa/calculator.spec.ts`, `e2e-geometry/calculator.spec.ts`.
- Acceptance (G2, G7; EN x = inline end, AR mirrored):

| Viewport | S1 side (default) | S2 combined | S3 bottom option | S4 floating |
|---|---|---|---|---|
| 1920x1080 | box at inline end inside the column; width 273..333 (R3 303 +-10%); height <= 415; bottom <= 1080; editor 1360 +-2 | calculator essential controls (display, digits, operators, =, Insert, Copy) fully visible without scrolling; Learning/Info section scrolls inside, >= 120 px tall | box fully inside region and viewport; >= 2/2 journal lines and Save visible | available; never covers the form (`coversRect` false) |
| 1366x768 | same width band; editor 806 +-2 | same | box fully inside; >= 1 complete line and Save visible | available (new; was unavailable) |
| 960x600 | width 240..320; compact keys; height <= 360; editor >= 560 | essential controls visible without scrolling the column | if no complete line would remain, falls back to side with a visible notice (RM-4) | may fall back to side with the existing notice |

  Switching side <-> bottom <-> floating (6 transitions) keeps display value, history, precision and insert target identical and returns focus to the switch control; no remount of the page (form input kept). Empty band: in S3 the region is not wider than calculator + widgets content + padding, or the unused band is <= 25% of the region width.
- Tests: unit (placement reducer, preference migration, state preservation across placements, decimal and insertion suites unchanged and green); Playwright (`qa/calculator.spec.ts` updated, new geometry spec); axe scan of the three placements.
- Review: independent Opus review with R3/R5 reference inspection. Effort: L. Risks: preference migration surprises a user who relied on the bottom dock (mitigate: one-time notice? only if the owner wants one: not added by default); the side column competing with Learning Mode at 960x600 (RM-4 fallback order); Tauri WebView2 font metrics (native check in RM-10).

### RM-6a Journal editor: lines reflow and header compaction (priority 4; page-level)
- Scope: remove the fixed `.jrn-grid { min-width: 52rem }` (`app.css:431`); container reflow of the lines grid per RG-5 (cards of 3 columns at work container <= 850 px, labels from `data-label`, header row visually hidden but kept for screen readers; 851..1020 px compact table); header compaction to the R4 targets; DataTable body cap (DF-07, `app.css:704`) measured with a 50-line fixture and changed only if the measurement shows a nested double scroll or a cap below the available height.
- Closes: DF-06, REQ-JRN-3, REQ-FIELD-2 (re-verified), REQ-JRN-1 (shared part), DF-07 (measured; kept or changed with evidence).
- Files: `web/pages/Journal.tsx`, journal CSS block, `web/journalGrid.test.tsx`, `web/journalOptionA.test.tsx`, `web/journalStickyCss.test.ts`, `qa/journalEditor.spec.ts`, `qa/fieldSizing.spec.ts`, `e2e-geometry/journal.spec.ts`.
- Acceptance: no horizontal scroll inside the lines wrapper or the page at any viewport/state (G5); at a work container <= 850 px every line is one card with account, description, debit, credit, cost centre reachable, amount inputs >= 144 px; 1366x768 S0: date 168 +-2, description 612 +-2, header <= 134 EN / 138 AR, one header row (REQ-FIELD-2, REQ-JRN-1); 1920x1080 S0: date 168 +-2, branch 256 +-2, description min(remaining row, 1024); keyboard order (Tab through a line, Enter adds a line) identical in table and card form, AR and EN; per-currency exact sums unchanged.
- Tests: unit (reflow markup, `data-label` per cell, keyboard order); Playwright journal editor spec; axe.
- Effort: M. Risks: card form changes the screen-reader experience (keep the table semantics or provide equivalent labels; axe and a manual NVDA check are listed for RM-10); `journalStickyCss.test.ts` expectations.

### RM-6b Journal editor in combined tool states (priority 4; page-level)
- Scope: verify and, where needed, adjust the journal with the RM-5 placements; close the R4-1 open target.
- Closes: DF-04 (journal), REQ-JRN-2, REQ-ADAPT-2 (journal), R4-F05 "960x600 combined NOT MET".
- Files: `web/pages/Journal.tsx` (only if needed), journal CSS, `e2e-geometry/journal.spec.ts`, `qa/fieldSizing.spec.ts`; `known-gaps.json` (remove DF-04).
- Acceptance (G4): complete journal lines fully visible above the sticky action bar at first paint, scroll 0, two-line mock: 1920 and 1366 in S0, S1, S2, S3 = 2/2; 960x600 in S0, S1, S2 >= 1 (was 0 in S1/S2) and Save fully visible; 960x600 S2 header <= 134 EN / 138 AR (was 201/208), date 168 +-2 where the row allows (R4 REGRESSION-SPEC); description editable end to end with 500 characters.
- Effort: S..M. Risk: the R4 960x600 header target may be infeasible with the column open; if so the conflict is reported once to the owner with measured numbers (CLAUDE.md conflict rule), not silently relaxed.

### RM-7 Semantic field sizing on every eligible screen (priority 5; page-level batches, after the RM-3 guard)
- Scope: give every `<Field>` on eligible screens a role (XS/S/M/L/XL/Fluid, `ui/fieldSizing.ts`) or a recorded exception; 71 of 379 uses had a role at the audit (batches 1..3, PRs 512, 513, 519, are part of that count or after it: recount at slice start). An eligibility test scans `web/pages/*.tsx` and fails on a `<Field>` without `size` and without an exception comment naming the reason. Batches (disjoint files):
  - RM-7a accounting masters: `ChartOfAccounts.tsx` (18), `CashAccounts.tsx` (10), `CashTransfers.tsx` (7), `CostCenters.tsx` (5), `Currencies.tsx` (2), `ExchangeRates.tsx` (6), `FiscalYears.tsx` (5), `Numbering.tsx` (3), `Branches.tsx` (5), `Warehouses.tsx` (6), `CostCenterPolicies.tsx` (2).
  - RM-7b parties and inventory: `Parties.tsx` (10), `PartyRoles.tsx` (9), `PartyApprovals.tsx` (3), `InventoryUnits.tsx` (4), `StockBalances.tsx` (12), `NegativeStock.tsx` (5), `NegativeExceptionPanel.tsx` (3), `StockAdjustmentPanel.tsx` (8), `InventoryAccounting.tsx` (3).
  - RM-7c settings, policies, imports and reports: `Imports.tsx` (17), `AttachmentRetention.tsx` (15), `ApprovalPolicies.tsx` (11), `FlowModePolicy.tsx` (5), `LedgerReports.tsx` (12), `FinancialStatements.tsx` (9), `CashMovementReport.tsx` (3), `FiscalClosing.tsx` (2), `Settings.tsx` (4), `Notes.tsx` (4), `AttachmentsPanel.tsx` (2), `History.tsx` (1), `StatementMapping.tsx` (1).
  - Excluded (exceptions to record): `Login.tsx`, `MfaStep.tsx`, `Security.tsx`, `Profile.tsx` (centred auth/account cards), and the remaining `<Field>` uses in pages already adopted (recount).
- Closes: DF-05, REQ-FIELD-1, R4-F05 master forms, D-447 "semantic field sizing applied consistently"; backlog item 8.
- Classification: page-level (the shared mechanism exists: `ui/Field.tsx`, `ui/fieldSizing.ts`, role CSS).
- Acceptance (G6, at 16 px root): wrapper widths XS 72..128, S 144..208, M 192..352, L 256..480, XL 320..672, Fluid >= 256 and <= 1024; no unroled input wider than 352 px on an operational screen at 1920; label and full value editable (no `maxlength` added, values never trimmed); AR and EN; 960x600 rows wrap on the role minimum (existing container rules) with no horizontal scroll; per-screen numbers in the PR for one representative form per page.
- Tests: eligibility unit test (static scan), per-batch geometry spec, existing `qa/inventoryFieldSizing.spec.ts`, `qa/pricingFieldSizing.spec.ts`, `qa/taxFieldSizing.spec.ts` unchanged and green.
- Effort: M per batch. Risks: role choice per field is a judgment (use the value's real length: codes XS/S, dates S, names M/L, descriptions Fluid; the reviewer checks each against the R4 role table); bilingual name pairs and pickers keep their explicit cases (R4 checklist "Shared implementation ownership").

### RM-8 Remaining approved Revision 3/4/5 discrepancies (priority 6)
Each sub-slice starts with a fresh check of `main` (P-5), names its requirement rows, and carries the same gates. Sub-slices that need an owner decision stay BLOCKED and are skipped (CLAUDE.md OPEN-decision rule).

| Sub-slice | Scope | Requirement | Depends | Files (indicative) | Acceptance | Effort |
|---|---|---|---|---|---|---|
| RM-8a | Document headers (commercial, stock, stocktake, cash voucher) at 960x600 AR/EN with tools open, measured per screen | R4 tracker "Remaining" item 3; R4-F11 follow-up | RM-5 | `CommercialDocuments.tsx`, `StockDocuments.tsx`, `Stocktakes.tsx`, `CashVouchers.tsx` (only if numbers fail) | header and >= 1 line row and the action bar visible in S0..S2 at 960x600 | M |
| RM-8b | List screens at 960x600: first table row visible without page scroll (chart of accounts first row at y 672..720 today, intro + two hint cards + filters above) | REQ-ADAPT-2, R5 ACCEPTANCE A; audit P4 | RM-3 | `ChartOfAccounts.tsx` and the shared list header pattern (`ListToolbar`, hint cards) | first data row fully visible at 960x600 S0 and S2 in AR/EN; R3 reference shows 7/10 rows | M |
| RM-8c | One shared record-header pattern check across the merged R4-7 headers (D-400 compaction) | R4 tracker "Remaining" item 4 | RM-8a | shared header component in `packages/ui` if extracted | identical header geometry rules on the four screens (+-2 px per role) | S..M |
| RM-8d | Tab strip and shared components re-measured after width removal (R4-F10 regression at 1920 operational width) | R4-F10, R4-6 | RM-3 | `qa/tabStrip.spec.ts` moved into the geometry gate | active tab fully in view after resize/direction/text-size change, 3 viewports | S |
| RM-8e | Revision 5 shell and command remainders that have a UI surface and no owner block: R5-2b remainder (snapshot contract, read-only refresh), R5-3b remaining screens, R5-4a full QAT (beyond the palette pins), R5-B3 remaining filters, R5-B4 routine import wizard, R5-B6 history/error views | R5 tracker section 0 and 3 | none from this roadmap (independent features); geometry gate applies | per R5 tracker slice plan | per R5 tracker acceptance + G3..G7 on each new surface | per R5 tracker |
| RM-8f | BLOCKED / DEFERRED, listed so they are not lost: R4-F12 density (D1), R4-F13 page sizes and tab memory (D2, D3), R4-F14 deferred screens, R5-3a Tools/Window menus (D-408), R5-4b server key (backend review), R5-5b shortcuts (section 8 evidence first), R5-6a..6c workspace tabs, R5-B5 blank template (backend decision), R5-C3 read-only pilot (own plan), R5-C4 / R5-S7 (DEFERRED, Phase 3.27), R5-OD3..OD5 | trackers | owner or prerequisite | none | n/a until unblocked | n/a |

### RM-9 Comprehensive regression and evidence pack (priority 7)
- Scope: on a fixed `main` SHA after RM-3..RM-8 merge: the full frontend unit suites, the whole Playwright smoke suite, the full `qa:screens` run (all screens, AR/EN, three sizes), the geometry gate with `known-gaps.json` empty for DF-01..DF-08, axe scan, backend and PostgreSQL suites as required by CLAUDE.md for the touched paths (none expected), real-backend `e2e-fullstack` specs, and a side-by-side reference/production image pack for the journal, a list, a document and a settings page in S0..S4. Pixel baselines for the geometry gate are created here from the independently verified implementation (never to make a failing test pass) in a separate reviewed PR.
- Acceptance: every gate green on the exact head; evidence filed under `docs/QA/design-fidelity-audit/evidence/rm-9/` separated into browser-mock, real-backend and (later) native; tracker rows moved to "IMPLEMENTED, BROWSER-VERIFIED" only where the evidence exists; Revision 3/4/5 acceptance (R4-8, R5-S8) is NOT claimed (owner step).
- Effort: M. Risk: late regressions in screens not covered by the geometry specs (mitigate: RM-2 harness covers one screen per type; RM-9 runs all).

### RM-10 Internal Windows preview package 17 (priority 7)
- Scope: after the merge cutoff and a freeze of `main`: build the internal unsigned preview with the existing `windows-test-package.yml` / `desktop-package.yml` workflows (workflow dispatch only, no workflow change), record the build-to-commit link (tag or recorded run id plus SHA; the audit could not verify this for Preview 16), update the owner install guide (`docs/WINDOWS-PREVIEW-*.md`), and run the native checks that can be run: calculator placements, journal at 1366x768 and 960x600 window sizes, AR/EN, Segoe UI metrics, NVDA spot check of the reflowed journal lines.
- Acceptance: build identity verifiable; native evidence reported separately and only for what was actually run on Windows; never called 1.0, never a release.
- Effort: M. Risk: no Windows host available to the agents (then native evidence stays NOT VERIFIED and the owner runs the checklist).

## 6. Shared-cause versus page-level classification summary

| Root cause | Shared fix (first) | Page-level follow-ups |
|---|---|---|
| RC-1 reference mapped onto existing code | RM-1 (D-446/D-447 recorded, v1.0 mapping superseded), RM-4, RM-5 | RM-6b, RM-8a |
| RC-2 conflicting references | RM-1 (owner decisions recorded, trackers reconciled) | none |
| RC-3 deviations recorded locally | RM-1 (tracker rows, DoD, deferral needs a named row), RM-2 (`known-gaps.json` shrink-only) | every slice's tracker row |
| RC-4 functional-only acceptance | RM-2 (G2..G7 in CI), RM-1 template | numbers in every PR |
| RC-5 geometry tests not gates | RM-2 | specs per slice |
| RC-6 review against intent | RM-1 template + RM-2 record check | every review record |
| DF-03 global cap | RM-3 | RM-7 field roles per page |
| DF-05 equal stretched tracks | RM-3 guard (`.fields` max track) | RM-7a/b/c |

## 7. Risks across the roadmap

1. Owner instruction for protected files (PR 534, RM-2) not recorded: RM-2 blocked, later slices would merge without a CI-enforced fidelity gate. Mitigation: report once; run the geometry harness locally and paste numbers; do not merge UI fidelity slices whose gate is only local unless the owner accepts that interim state (escalation, not an agent decision).
2. `app.css` contention: without RM-2b, lanes A/B/C serialize and the schedule stretches by about the sum of their CSS work.
3. Preference migration of the calculator placement (`docked` -> `side`) changes behaviour for existing users; it follows D-446 (side default), but a user-visible notice is not added unless the owner asks.
4. 960x600 is tight in the references too (R3 shows 1/3 journal rows; its bottom option 0/3): targets are ">= 1 complete row and Save", not the reference's row count; if a target proves infeasible it goes to the owner with numbers.
5. Hosted-runner geometry differs from Windows WebView2 (fonts, scrollbars): tolerances only for platform differences; native evidence separate (G8).
6. Removing the cap at 1920 may expose layout defects on screens without geometry coverage: RM-3 defaults unknown routes to `bounded`; RM-9 runs every screen.
7. Tracker drift (P-5 shows rows already stale on the day of writing): each slice re-reads `main` and the REST PR list before starting.

## 8. Review requirements (all slices)

The independent reviewer is a separate Claude agent or session that receives the full diff against `origin/main`, opens the references of section 2 (lab source and the package PNG/PDF evidence) and the PR's production screenshots personally, reruns the geometry spec on the exact head, and records in the design-fidelity section of the review record: references opened (paths), image pairs, measured numbers versus the acceptance table, and a verdict. A documented deviation is not an accepted deviation; a green CI run and generated screenshots are not proof of fidelity. Every Critical, High and Medium finding is fixed before merge (CLAUDE.md per-task rule); Lows are fixed or recorded. RM-2 and any change to CLAUDE.md, `tools/verify/**`, `.github/required-checks.json` or `verification.yml` needs the owner's explicit instruction and is never self-merged without it.

## 9. Outstanding requirement tracker (nothing here is implemented, verified or accepted)

Status vocabulary: NOT STARTED; PARTIAL (some code exists on `main`, the gap is named; this is not a claim of completion); BLOCKED (owner decision or prerequisite); DEFERRED (owner or package); OPEN-PROCESS (a governance or record item).

| Req / item | Source | Gap | Slice | Status |
|---|---|---|---|---|
| D-445 records, DoD file, review template section | governance text (PR 534) | P-1..P-4 | RM-1 | OPEN-PROCESS (PR 534 open) |
| DF-09 tracker rows, R4-1 960 target reopened | audit | rows missing | RM-1 | NOT STARTED |
| DF-08 geometry gate in CI | audit, governance | `e2e-qa` runs only via `qa:screens` | RM-2 | BLOCKED (owner CI instruction row, P-3) |
| D-447 (2) cap removed on operational screens / DF-03 / REQ-WIDTH-1..4 | owner 2026-12-05 | `--content-max` on every screen | RM-3 | NOT STARTED |
| D-447 (2) bounded widths for settings, dialogs, simple forms | owner 2026-12-05 | no per-screen policy | RM-3 | NOT STARTED |
| D-447 (2) adaptive with calculator + Learning + Info + navigation | owner 2026-12-05, REQ-ADAPT-1/2 | width-only engine, bottom ignored | RM-4 | PARTIAL (width folding exists) |
| D-446 (1) side-docked compact calculator default / DF-01 / REQ-CALC-3, -5 | owner 2026-12-05 | no side dock | RM-5 | NOT STARTED |
| D-446 (1) floating preserved and usable / DF-02 | owner, REQ-CALC-1 | float only above ~1672 px windows | RM-5 (after RM-6a) | PARTIAL (float exists) |
| D-446 (1) bottom optional, not default | owner | bottom is the only dock | RM-5 | NOT STARTED |
| D-446 (1) switching preserves state | owner | docked/floating switch preserves it; side placement absent | RM-5 | PARTIAL |
| D-446 (1) essential controls visible, no clipping | owner, audit fact 2 | box 215..231 px in a 200 px region | RM-5 | NOT STARTED |
| D-446 (1) exact decimal arithmetic, explicit insertion preserved | owner | must not regress | RM-5 | PARTIAL (exists; preservation to be proven by the slice) |
| DF-04 / REQ-JRN-2 / REQ-ADAPT-2: journal row + Save at 960x600 with tools | audit, R4, R5 | 0 of 2 lines | RM-4, RM-6b | NOT STARTED |
| DF-06 / REQ-JRN-3: lines reflow | R3 reference | fixed 52rem | RM-6a | NOT STARTED |
| REQ-JRN-1: header <= 134 EN / 138 AR at 960x600 combined | R4 REGRESSION-SPEC | 201 / 208 | RM-6a, RM-6b | NOT STARTED (1366 closed part met per R4-1 evidence; re-verified in RM-6a) |
| DF-07 table body cap | audit | impact not measured with real row counts | RM-6a | NOT STARTED |
| DF-05 / REQ-FIELD-1 / R4-F05 master forms | R4 checklist P1, D-447 | 71 of 379 roled at audit; batches 1..3 merged since | RM-3 guard, RM-7a/b/c | PARTIAL |
| R4 remaining 3: document headers at 960x600 | R4 tracker | not measured per screen | RM-8a | NOT STARTED |
| R5 ACCEPTANCE A: first business row reachable at 960x600 on lists | R5 | chart of accounts first row below fold | RM-8b | NOT STARTED |
| R4 remaining 4: shared record-header pattern | R4 tracker | per-screen compaction | RM-8c | NOT STARTED |
| R4-F10 tab strip at new widths | R4 | spec not in CI | RM-8d | PARTIAL |
| R5-2b remainder (snapshot contract, refresh) | R5 tracker | contract not done | RM-8e | PARTIAL |
| R5-3b contextual bindings, remaining screens | R5 tracker | four Refresh batches merged (517, 518, 524, 526); remainder to recount | RM-8e | PARTIAL |
| R5-4a Quick Access Toolbar beyond palette pins | R5 tracker | reduced increment merged (511) | RM-8e | PARTIAL |
| R5-B3 owner and reviewer-queue filters | R5 tracker | adapter filter merged (476) | RM-8e | PARTIAL (reviewer queue needs a backend slice) |
| R5-B4 routine import wizard | R5 tracker | not started | RM-8e | NOT STARTED |
| R5-B6 history and error-report views | R5 tracker | not started | RM-8e | NOT STARTED |
| R5-B7 mapping aids | R5 tracker | PR 506 merged; acceptance not done | RM-9 evidence | PARTIAL |
| R4-F12 density, R4-F13 page sizes / tab memory | R4 D1..D3 | owner | RM-8f | BLOCKED |
| R4-F14 deferred screens | R4 | no routes | RM-8f | DEFERRED |
| R5-3a Tools / Window menus | R5, D-408 | not safely startable | RM-8f | BLOCKED |
| R5-4b, R5-5b, R5-6a..6c, R5-B5 blank template, R5-C3 | R5 tracker | prerequisites | RM-8f | BLOCKED |
| R5-S7 / R5-C4 financial adapters, R5-OD3..OD5 | R5, owner | Phase 3.27 | RM-8f | DEFERRED / BLOCKED |
| R4-8 / R4-F15 Revision 4 release acceptance | R4 | not started | RM-9 (evidence only), owner acceptance | NOT STARTED |
| R5-S8 Revision 5 release acceptance | R5 | not started | RM-9 (evidence only), owner acceptance | NOT STARTED |
| Revision 3 final acceptance | audit section 4 | none | RM-9 evidence, owner acceptance | NOT STARTED |
| Native Windows/Tauri visual and accessibility verification of the corrected layout | audit backlog 12, V-items | none | RM-10 | NOT STARTED |
| Windows preview build-to-commit traceability | audit uncertainty (Preview 16) | no tag or recorded link | RM-10 | NOT STARTED |
