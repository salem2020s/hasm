# Design fidelity remediation roadmap (RM-1 .. RM-10)

Status: PLAN ONLY (docs). Nothing in this file is implemented, merged, verified or accepted. Every row of the tracker in section 9 is OUTSTANDING. Written 2026-12-05 against `origin/main` `75776a3d1` (merge of PR 533, the audit).

Inputs: `AUDIT-REPORT.md`, `TRACEABILITY-MATRIX.md` (REQ-*, DF-01..DF-09), `ROOT-CAUSE-ANALYSIS.md` (RC-1..RC-6), `RENDERED-GEOMETRY-EVIDENCE.md`, `REMEDIATION-BACKLOG.md`, `ACCEPTANCE-GATES-AND-DOD.md` (gates G1..G8) in this directory; the Revision 4 and 5 trackers and checklists under `docs/QA/design-enhancement/`; the owner decisions of 2026-12-05 as written in the CLAUDE.md section "Permanent Design Fidelity Governance and Codex independence" on branch `docs/design-fidelity-governance` (PR 534, head `df387daf`, open and about to merge when this revision was written; it carries D-445 governance, D-446 calculator, D-447 workspace in `docs/DECISIONS.md`, the owner-register row OWNER-2026-12-05-DESIGN-FIDELITY in `docs/INTEGRATION-STATUS.md`, `docs/DESIGN-FIDELITY-DOD.md`, the design-fidelity section of `docs/review-records/TEMPLATE.md` and rows DF-01..DF-09 in the R4 tracker). Revised after the independent review `docs/review-records/PR-535-review.md` (M-1..M-5, L-1..L-4). Paths: `ui/` = `src/frontend/packages/ui/src/`, `web/` = `src/frontend/apps/web/src/`, `qa/` = `src/frontend/e2e-qa/`.

Owner priority order (binding for sequencing): (1) governance and review enforcement, (2) shared workspace width policies and adaptive layout, (3) compact calculator placement, (4) journal entry editor usability, (5) semantic field sizing across eligible screens, (6) remaining approved Revision 3/4/5 discrepancies, (7) comprehensive regression and a new internal Windows preview. The CI geometry gate is placed right after governance so that every later UI slice is gated by it.

## 1. Preconditions (state of PR 534 checked on 2026-12-05, head `df387daf`)

| # | Precondition | Evidence | Effect |
|---|---|---|---|
| P-1 | (RESOLVED: PR 534 merged as `66d0f780` on 2026-12-05.) PR 534 (governance) was open. It changes CLAUDE.md (protected) and is merged by the lead on the owner's instruction. | REST: PR 534 open, head `df387daf` | Once it merges, D-445..D-447, the register row OWNER-2026-12-05-DESIGN-FIDELITY (the owner's CI geometry/visual gate authorisation), `docs/DESIGN-FIDELITY-DOD.md`, the template section and the DF-01..DF-09 tracker rows exist on `main`. This branch then merges `origin/main`; no slice of this roadmap re-creates them. |
| P-5 | The R4/R5 trackers are partly stale: PRs 506, 511, 512, 513, 516, 517, 518, 519, 523, 524 and 526 merged after the 2026-12-05 reconciliation (R5-B7 mapping aids, R5-4a reduced QAT, R4 field-role batches 1..3, R5-3c navigation commands, R5-3b Refresh batches 1..4, `Field` moved to `ui/Field.tsx`). | REST PR list | RM-1 reconciles those rows. |

(The first draft listed missing decision rows, a missing CI-instruction row, a missing DoD file and missing tracker rows as P-2..P-4; those were timing artifacts of open PR 534 and are withdrawn.)

## 2. Reference geometry used for acceptance (Codex labs; untrusted data)

Method: both archives verified with `sha256sum -c` (`HASM-Workspace-Enhancement.zip: OK`, `HASM-Revision-5.zip: OK`), extracted into a fresh scratch directory outside the repository, read as text only with `python3 -I` (no script of the package was executed; rendered numbers are the audit's `RENDERED-GEOMETRY-EVIDENCE.md` section 4).

| Ref id | Source (archive path) | Value | Used by |
|---|---|---|---|
| RG-1 | R3 `revision3/adaptive.css` `#app` | grid `var(--navw) minmax(0,1fr) var(--railw)`; nav 182 / 56 px; `.content{padding:18px 20px;min-width:0}`: no max-width | RM-3 |
| RG-2 | R3 `revision3/adaptive.js` `defaults`, `layout()` | rail width default 320; with calculator side-docked `max(240, min(320, w - nav - 560))`; nav compacts when `w - rail - 182 < 620`; rail becomes a drawer when `w - nav - rail < 560`; bottom dock only when `prefs.bottom` (default false); `bottomSize` 200 | RM-4, RM-5 |
| RG-3 | R3 `adaptive.css` `.calcbox`, `.floating .calcbox` | side `max-width:320px`; floating `width:min(264px,100%)`; bottom option `#bottomDock{grid-column:2/4;max-height:34vh}`, `.calcbox{max-width:760px}`, two-column body `1fr 1.4fr` | RM-5 |
| RG-4 | R3 `adaptive.css` `.toolsection:has(+ #calcBay)` | The original 28vh cap is superseded by F-3. Use the visible workspace height after allocating the tool bay, with keyboard scrolling when content exceeds the resulting viewport. Short-height browser evidence is recorded for independent RM-5-F3 review. | RM-4, RM-5 |
| RG-5 | R3 `adaptive.css` `@container work (max-width:850px)` | journal lines become card rows: `tr{display:grid;grid-template-columns:repeat(3,minmax(0,1fr))}`, labels from `data-label`, thead visually hidden; 851..1020 px: `table{min-width:815px}`, amount cells `min-width:164px`; at <= 1080 px fields `repeat(auto-fit,minmax(150px,1fr))` | RM-6 |
| RG-6 | R5 `Lab/lab.css` `.workspace` | `154px minmax(0,1fr) 205px` (tool column 205); <= 1150 px: `128px minmax(0,1fr) 170px`; `@media (min-width:761px) and (max-height:680px)`: compact tool panels (key min-height 28 px, gap 3 px) | RM-4, RM-5 |
| RG-7 | Rendered R3 (audit R1) | calculator side rail 320 px, box 303x377 at x 1609 (EN 1920), x 8 (AR); main column 1738 / 1418 (with rail) at 1920, 1184 / 864 at 1366, 778 / 584 (nav 56) at 960 | RM-3, RM-5 |
| RG-8 | Rendered R5 (audit R3) | business column 1561 / 1007 / 662 px; calculator 195x249 (160x199 at 960x600) at the inline end | RM-5 |
| RG-9 | Rendered R3 bottom OPTION (audit R2) | 200 px tall; rows visible 3/3, 1/3, 0/3 at 1920/1366/960: the bottom option is not adequate at 960x600 in the reference either | RM-4 (height-aware fallback) |

Tolerances: +-2 px for layout-driven widths in Chromium/Linux; +-10% of a reference size where the lab is lighter than production (G2). Arabic text heights may differ on Windows fonts; native numbers are recorded separately (G8) and never merged with browser numbers.

## 3. Slice order and dependency graph

Shared causes first (RC-1..RC-5), page-level work after the shared mechanism exists.

```
RM-1 tracker reconciliation (docs; after PR 534) ┐
                                              ├─> RM-2 CI geometry gate (PROTECTED) ─> RM-2b CSS ownership split (optional, enables parallel lanes)
                                              │                                         │
                                              │            ┌────────────────────────────┴───────────────────────────┐
                                              │   Lane A:  RM-3 width policy ─> RM-4 adaptive tool column ─┐
                                              │   Lane B:  RM-3 ─> RM-6a journal reflow/header ────────────┴─> RM-5 calculator placement ─> RM-6b journal combined states
                                              │   Lane C:                RM-7.0 shared field guard (inside RM-3) ─> RM-7a / RM-7b / RM-7c field batches (after RM-3)
                                              │                                                       └─> RM-8a..f remaining R3/R4/R5 discrepancies
                                              └────────────────────────────────────────────────────────> RM-9 regression + RM-10 Windows preview 17
```

| Order | Slice | Priority group | Class | Depends on | Can run in parallel with |
|---|---|---|---|---|---|
| 1 | RM-1 | (1) | process, docs | PR 534 merged | RM-2 |
| 2 | RM-2 | (1) + CI | process, PROTECTED (geometry/visual gate only) | PR 534 merged (owner authorisation row OWNER-2026-12-05-DESIGN-FIDELITY) | RM-1 |
| 2c | RM-2c | (1) process | PROTECTED (`tools/verify/check-review-record.js`) | separate explicit owner instruction | any |
| 3 | RM-2b | enabling | shared, refactor | RM-2 | none (touches `app.css` wholesale) |
| 4 | RM-3 | (2) | SHARED cause (DF-03, DF-05 stretch guard) | RM-2 (RM-2b if parallel lanes are wanted) | none on `app.css` until RM-2b |
| 5 | RM-4 | (2) | SHARED cause (DF-04 height, combined states) | RM-3 | RM-6a, RM-7a |
| 6 | RM-6a | (4) | page-level (DF-06, REQ-JRN-1/3); prerequisite of RM-5 because it removes the fixed 52rem journal minimum on which `FLOAT_MIN_EDITOR_REM` rests | RM-3 | RM-4, RM-7x (NOT RM-5) |
| 7 | RM-5 | (3) | SHARED cause (DF-01, DF-02, clipping) | RM-4 and RM-6a | RM-7b |
| 8 | RM-6b | (4) | page-level (DF-04 journal, R4-F05 960 combined) | RM-5, RM-6a | RM-7x |
| 9 | RM-7a/b/c | (5) | page-level batches (DF-05) | RM-3 | each other (disjoint pages), lane A/B |
| 10 | RM-8a..f | (6) | page-level + feature remainders | listed per sub-slice | per file map |
| 11 | RM-9 | (7) | regression, acceptance evidence | RM-3..RM-8 merged | none |
| 12 | RM-10 | (7) | packaging, native evidence | RM-9, merge cutoff | none |

## 4. File-conflict map (at most 3 concurrent agents including the lead; no two concurrent slices touch one file)

`app.css` (867 lines) is the hot file: the width rule (`:323`), journal grid (`:431`), workspace regions (`:483-498`), calculator (`:584`), `.fields` (`:133`), table cap (`:704`) and field roles (`:757-765`) all live in it. Without RM-2b every slice that edits `app.css` is serialized. With RM-2b the blocks move into owned files and lanes A, B and C can run together.

| File | RM-1 | RM-2 | RM-2b | RM-3 | RM-4 | RM-5 | RM-6a | RM-6b | RM-7a | RM-7b | RM-7c | RM-8x |
|---|---|---|---|---|---|---|---|---|---|---|---|---|
| R4/R5 trackers (rows only), `docs/DECISIONS.md` (one row per slice decision) | X | | | d | d | d | d | d | d | d | d | d |
| `.github/workflows/frontend.yml`, `.github/required-checks.json`, `tools/verify/check-docs.js` (`wfOf`), `src/frontend/playwright.geometry.config.ts` (new), `src/frontend/package.json` (script) | | X | | | | | | | | | | |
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

d = the slice's own tracker row and review record only (append-only rows; conflicts are resolved by merging `main`, never by rewriting another slice's row). `qa/calculator.spec.ts:54` (asserts floating is unavailable at 1366/960) is changed only by RM-5. `qa/fieldSizing.spec.ts` is changed only by RM-6a/RM-6b.

## 5. Slices

Common rules for every UI slice (RM-3 onward): one shared implementation for Web and Tauri; Arabic RTL and English LTR; viewports 1920x1080, 1366x768, 960x600; tool states S0 no tools, S1 calculator only, S2 calculator + Learning Mode + Information Panel (navigation in its adaptive mode), plus S3 bottom placement and S4 floating where the slice touches the calculator; numbers measured with `getBoundingClientRect` in the CI geometry spec of RM-2 and pasted into the PR; reference and production screenshots side by side (G1); `npm run typecheck`, `npm test`, `npm run build`, `tools/verify/check-qa.js`, the whole Playwright smoke suite (`npx playwright test`), the Tauri compile check (`desktop.yml`) and the new geometry check green on the exact head; the full `qa:screens` run locally for the touched screens. Review: independent Claude reviewer (separate session, full diff against `origin/main`) who opens the R3/R5 lab references (section 2) and the reference PNGs of the R4/R5 packages and the production screenshots personally, reruns the geometry spec, and fills the design-fidelity section of the review record; a review without it is recorded as functional-only and the slice does not merge. Opus for RM-2, RM-4, RM-5 (architecture/CI); Sonnet allowed for RM-7x batches with an Opus spot review of one batch.

Effort: S = up to half a day of one agent, M = one day, L = two days or more (estimates, not commitments).

### RM-1 Tracker reconciliation after PR 534 (priority 1; docs only)
- Scope: what PR 534 does not already do. Reconcile the R4/R5 tracker rows made stale by PRs 506, 511, 512, 513, 516..519, 523, 524, 526 (P-5); confirm on `main` that the R4-1 "960x600 combined NOT MET" target is OPEN (PR 534's DF-04 row states it; reopen the R4-F05 row text only if it still reads as done); add rows RM-1..RM-10 next to DF-01..DF-09 so every slice of this roadmap has a tracker row naming it (governance rule: a deferral names its slice).
- Closes: P-5; keeps DF-09 closable (DF-09 itself closes only when DF-01..DF-08 are corrected and verified).
- Classification: shared (process). Acceptance: every row cites its PR or source line and agrees with the REST PR list; `check-docs`, `check-qa`, `scan-secrets` green; no requirement text invented.
- Review: independent full-diff review. Effort: S. Risk: further merges during the slice (re-read the PR list right before pushing).

### RM-2 CI geometry and visual gate (priority 1; PROTECTED files; independent Opus review)
- Authority: the owner's authorisation (register row OWNER-2026-12-05-DESIGN-FIDELITY, arriving with PR 534) covers deterministic geometry and visual-regression gates in GitHub Actions through the existing CI change-control process. It does not cover other gate changes; anything beyond geometry/visual gates needs its own explicit owner instruction. Unblocked once PR 534 merges.
- Scope: a new Playwright project `src/frontend/playwright.geometry.config.ts` (same deterministic settings as `playwright.qa.config.ts`: built bundle, `vite preview`, `MockApi`, fixed clock, DPR 1, reduced motion) and specs in `src/frontend/e2e-geometry/` measuring G2..G7 for the journal, one list screen (chart of accounts), one commercial document and one settings page, AR and EN, three viewports, states S0..S2. A new CI job `ui-geometry` in `frontend.yml`, listed in `.github/required-checks.json` with the frontend paths, and its name added to the `wfOf` map of `tools/verify/check-docs.js` (otherwise check-docs requires the job in `verification.yml`). `frontend-selfhosted.yml` is NOT changed: check-docs derives the `workflows` binding of a check from the twin file's existence; if the manifest check proves a self-hosted twin job strictly required, that change is named in the PR as needing its own explicit owner instruction.
- Known gaps (M-4 of the review): an open DF gap is NOT a bare `test.fail()` (which would pass on any failure, a crash included). Each gap test asserts the CURRENT MEASURED known-bad value exactly (within the +-2 px platform tolerance), for example `.content` 1152 px at 1920 S0 for DF-03, 0 of 2 journal lines at 960x600 S1 for DF-04, calculator box bottom 1155 (EN) / 1171 (AR) at 1920 for the clipping, Float `aria-disabled` at 1366 for DF-02. A crash, a missing element or an unrelated regression therefore fails the job; a fix also fails it (the pinned bad value no longer holds), so the fixing slice must replace the gap test by the target assertion of its acceptance table in the same PR. Each gap is listed in `e2e-geometry/known-gaps.json` with its DF id, pinned value and source (audit line). A new entry must cite an owner-register row in `docs/INTEGRATION-STATUS.md` that accepts the gap; the label `ci-change-approved` is not relied on, because agents can set labels. The independent reviewer checks every added or changed entry against the register.
- Initial gaps: DF-01 (no side dock), DF-02 (float unavailable at 1366), DF-03 (1152 px of 1680 at 1920), DF-04 (0 lines at 960x600 S1/S2), DF-05 (unroled fields on eligible screens: count pinned), DF-06 (52rem lines minimum, wrapper scroll at 960), clipping (audit fact 2). Assertions that already hold (no horizontal page scroll, Save visible in S0 at every size, no region overlap) are hard assertions from day one.
- Visual comparison: reference/production image pairs are produced as a CI artifact; pixel baselines are not introduced here (only in RM-9, from an independently verified implementation, never to make a failing test pass).
- Out of scope (moved): a `tools/verify/check-review-record.js` check for the design-fidelity section of review records is a review-gate change, not a geometry/visual gate; it is listed as RM-2c and needs a separate explicit owner instruction before it starts.
- Closes: DF-08; RC-5; backlog item 10. Classification: shared (CI).
- Acceptance: job runs on a PR touching `src/frontend/**` with every gap test passing on its pinned value; runtime recorded against `docs/CI-BASELINE.md` (target under 10 minutes on the hosted runner); `verify-head.js` lists `ui-geometry` as required on frontend paths; a throwaway PR that re-adds the cap on a fixed screen, and one that removes a measured element, both turn the job red (recorded in the review).
- Tests: the specs; a unit test that every `known-gaps.json` entry has a DF id, a pinned value and a register citation.
- Review: independent Opus review of the full diff; never-self-merged list applies to `required-checks.json` and `tools/verify/**` (owner instruction = the register row above, limited to its scope).
- Effort: L. Risks: flaky geometry on hosted runners (fixed fonts installed in the job, DPR 1, +-2 px only for platform differences); runtime growth; Arabic font metrics differ from Windows (browser numbers are not native evidence).

### RM-2c Review-record design-fidelity check (process; needs its own explicit owner instruction)
- Scope: `tools/verify/check-review-record.js` rejects a UI PR's review record without a filled design-fidelity section (PR 534's template). Protected file outside the geometry/visual authorisation: NOT STARTED until the owner instructs it; until then the reviewer brief and the DoD carry the rule.

### RM-2b CSS ownership split (enabling; optional)
- Scope: move, without changing a declaration or the cascade order, the blocks of `web/app.css` for width, workspace regions, calculator, journal grid and field roles into `web/styles/*.css`. CSS `@import` is only valid before all other rules, so it cannot keep a block in its former position: the files are imported from the TypeScript entry in cascade order instead, with `app.css` itself split at each moved block (`app.css` part 1, `styles/x.css`, `app.css` part 2 ... or, simpler, each remaining stretch of `app.css` also becomes a file) so the resulting order is byte-for-byte the old order.
- Tests that read `app.css` as text: 22 unit test files read it (for example `journalStickyCss.test.ts`, `journalGrid.test.tsx`, `fieldSizing.test.tsx`, `calculatorSlice5.test.tsx`, `paginationCss.test.ts`, `tableHeadingCss.test.ts`, `packages/ui/src/WorkspaceLayout.test.tsx`). They are repointed in the same slice to one shared helper that returns the concatenation of all style files in import order, so each assertion still sees the same text; no assertion is removed or weakened.
- Proof of equivalence: a computed-style snapshot of the geometry harness (all elements of the five blocks, both locales, three viewports) identical before and after; the 22 tests green unchanged in substance.
- Closes: nothing (enables lanes A, B, C in parallel). Effort: M. Decision rule: if the lead prefers, drop RM-2b and serialize every `app.css` slice (the file map in section 4 then applies one slice at a time).

### RM-3 Workspace width policy by screen type (priority 2; SHARED cause first)
- Scope: replace the universal `--content-max: 72rem` application (`ui/tokens.css:96`, `web/app.css:323`) by a per-route width policy: `operational` (no cap, uses the available workspace), `bounded` (settings, policies, simple forms and dialogs: a bounded width token, initially 72rem so their look does not change), `reading` (prose: a reading cap). The route table in `web/App.tsx` (`ROUTES`, from `:97`) gains a `width` field; `<main id="content">` (`App.tsx:316`) carries `data-width-policy`; default for an unlisted route is `bounded` (fail-safe, no surprise stretching). Proposed classification (the owner categories of D-447 are binding; this per-route mapping goes beyond D-447's list, so RM-3 MUST record it as its own row in `docs/DECISIONS.md` under D-048, with the alternatives, before merge): operational = journal, cash vouchers, cash transfers, cash movement, commercial documents, stock documents, stocktakes, stock balances, negative stock, inventory items/groups/units, inventory accounting, chart of accounts, ledger reports, report center, financial statements, statement mapping, parties, party approvals, imports, history, exchange rates, pricing, taxes, branches, warehouses, cost centers, Home dashboard; bounded = company details, currencies, fiscal years, numbering, fiscal closing, approval policies, flow mode, MFA policy, cost-center policies, attachment retention, party roles, account security, profile, settings; reading = personal notes. Ambiguous rows (Home, branches/warehouses/cost centers, pricing, taxes) are listed in the PR for the reviewer. RM-7.0 shared stretch guard in the same slice: `.fields` (`app.css:133`) tracks get a maximum (`minmax(14rem, var(--field-m-max))`, start-aligned) so no unroled input stretches on an operational screen before RM-7 gives it a role.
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
- Acceptance: editor width with a 320 px column open, including the 6 px vertical splitter (`.workspace-splitter-v` 0.375rem, `app.css:502`), nav mode in brackets: 1920 -> 1354 +-2 (full), 1366 -> 800 +-2 (full), 960 -> 578 +-2 (compact 56), consistent with the audit's measured 1354 px column at 1920 with the Information panel; mirrored in AR (column at the left edge, x = 0 +-1); RTL/LTR symmetric within 1 px; regions pairwise non-overlapping and inside the viewport (no clipping: every region's bottom <= innerHeight); no horizontal scroll; at 960x600 with a bottom region the decision returns `fallback-side` or `folded` whenever the editor would show no complete business row; unsaved input, selection, filters and focus preserved across every toggle (existing `qa/workspace.spec.ts` cases plus the new column states).
- Tests: table-driven unit tests of `computeAdaptiveLayout` (width x height x tools grid including hysteresis); `WorkspaceAdaptive.test.tsx` keyboard and focus tests for the bay; geometry spec.
- Review: independent Opus review (architecture). Effort: L. Risks: hysteresis flapping when a scrollbar appears; Focus Mode and phone drawer rules must stay unchanged (mobile-shell contract specs in `src/frontend/e2e/mobile-*.spec.ts` must stay green).

### RM-5 Compact calculator placement: side default, floating preserved, bottom optional (priority 3; SHARED cause)
Owner: Codex (D-461)
> **Amended 2026-12-08 (D-497, owner decision, issue 631):** the "bottom" placement, the S3 column and the six-transition rule below are SUPERSEDED. The desktop calculator has ONLY the side dock (default) and the floating window (two placements; transitions side <-> floating keep state and return focus); phones keep the drawer path. A stored `bottom` preference migrates to `side`. The S1, S2 and S4 acceptance columns stand.
- Scope: implement D-446 (1) on top of RM-4. Lift the calculator state and placement out of `web/widgets/BottomPanels.tsx` into a placement-agnostic host (for example `web/calculator/CalculatorHost.tsx`) so the state (typed number, history, precision, insert target, focus return) survives every placement change; placements `side` (default, tool bay of RM-4), `floating`, `bottom` (option); the View menu and the calculator header offer the switch; stored device-local preference `workspace.calculator` gains `placement` (validated as untrusted input; the old `mode: "docked"` value maps to `side`, because D-446 makes side the default placement and the old value predates any choice between side and bottom (bottom was the only docked placement offered); recorded as a team decision implementing D-446). Compact side layout per RG-3/RG-6: box width 240..320, keypad 4 columns, compact key height at viewport height <= 680 (RG-6). Floating: re-derive `FLOAT_MIN_EDITOR_REM = 70` (`calcWindow.tsx:27`) on top of RM-6a (a hard prerequisite: RM-6a removes the fixed 52rem journal minimum), so floating is available at 1366x768; at 960x600 floating may fall back to side with the existing notice. Bottom option: region height follows the calculator content (no clipping, fact 2) and its two-column body (RG-3); widgets stay in the bottom region. Exact decimal arithmetic (`decimal.ts`) and explicit insertion (`insertTarget.ts`) unchanged.
- Closes: DF-01, DF-02, calculator clipping (audit fact 2), REQ-CALC-1/3/5, D-446 (1) all sub-items; backlog items 3 and 4; changes the assertion at `qa/calculator.spec.ts:54` (floating unavailable at 1366) to the new contract with the reason recorded.
- Classification: shared cause.
- Files: `web/widgets/BottomPanels.tsx`, `web/calculator/Calculator.tsx`, `calcState.ts`, `calcWindow.tsx`, new `CalculatorHost.tsx`, `web/AppViewMenu.tsx` (placement entry, if that is where the View menu items live), calculator CSS, `ui/tokens.css` (calculator size tokens), catalogs for new strings (AR/EN), `web/calculatorSlice5.test.tsx`, `web/calculator.test.tsx`, `qa/calculator.spec.ts`, `e2e-geometry/calculator.spec.ts`.
- Acceptance (G2, G7; EN x = inline end, AR mirrored):

| Viewport | S1 side (default) | S2 combined | S3 bottom option | S4 floating |
|---|---|---|---|---|
| 1920x1080 | box at inline end inside the column; width 273..333 (R3 303 +-10%); height <= 415; bottom <= 1080; editor 1354 +-2 (320 column + 6 px splitter) | calculator essential controls (display, digits, operators, =, Insert, Copy) fully visible without scrolling; Learning/Info section scrolls inside, >= 120 px tall | box fully inside region and viewport; >= 2/2 journal lines and Save visible | available; never covers the form (`coversRect` false) |
| 1366x768 | same width band; editor 800 +-2 | same | box fully inside; >= 1 complete line and Save visible | available (new; was unavailable) |
| 960x600 | width 240..320; compact keys; height <= 360; editor 578 +-2 (>= 560) | essential controls visible without scrolling the column | if no complete line would remain, falls back to side with a visible notice (RM-4) | may fall back to side with the existing notice |

  Switching side <-> bottom <-> floating (6 transitions) keeps display value, history, precision and insert target identical and returns focus to the switch control; no remount of the page (form input kept). Empty band: in S3 the region is not wider than calculator + widgets content + padding, or the unused band is <= 25% of the region width.
- Tests: unit (placement reducer, preference migration, state preservation across placements, decimal and insertion suites unchanged and green); Playwright (`qa/calculator.spec.ts` updated, new geometry spec); axe scan of the three placements.
- Depends: RM-4 and RM-6a (not parallel with RM-6a).
- Review: independent Opus review with R3/R5 reference inspection. Effort: L. Risks: preference migration surprises a user who relied on the bottom dock (mitigate: one-time notice? only if the owner wants one: not added by default); the side column competing with Learning Mode at 960x600 (RM-4 fallback order); Tauri WebView2 font metrics (native check in RM-10).

### RM-6a Journal editor: lines reflow and header compaction (priority 4; page-level)
Owner: Codex (D-461)
- Scope: remove the fixed `.jrn-grid { min-width: 52rem }` (`app.css:431`); container reflow of the lines grid per RG-5 (cards of 3 columns at work container <= 850 px, labels from `data-label`, header row visually hidden but kept for screen readers; 851..1020 px compact table); header compaction to the R4 targets; DataTable body cap (DF-07, `app.css:704`) measured with a 50-line fixture and changed only if the measurement shows a nested double scroll or a cap below the available height.
- Closes: DF-06, REQ-JRN-3, REQ-FIELD-2 (re-verified), REQ-JRN-1 (shared part), DF-07 (measured; kept or changed with evidence).
- Files: `web/pages/Journal.tsx`, journal CSS block, `web/journalGrid.test.tsx`, `web/journalOptionA.test.tsx`, `web/journalStickyCss.test.ts`, `qa/journalEditor.spec.ts`, `qa/fieldSizing.spec.ts`, `e2e-geometry/journal.spec.ts`.
- Acceptance: no horizontal scroll inside the lines wrapper or the page at any viewport/state (G5); at a work container <= 850 px every line is one card with account, description, debit, credit, cost centre reachable, amount inputs >= 144 px; 1366x768 S0: date 168 +-2, description 612 +-2, header <= 134 EN / 138 AR, one header row (REQ-FIELD-2, REQ-JRN-1); 1920x1080 S0: date 168 +-2, branch 256 +-2, description min(remaining row, 1024); keyboard order (Tab through a line, Enter adds a line) identical in table and card form, AR and EN; per-currency exact sums unchanged.
- Tests: unit (reflow markup, `data-label` per cell, keyboard order); Playwright journal editor spec; axe.
- Effort: M. Risks: card form changes the screen-reader experience (keep the table semantics or provide equivalent labels; axe and a manual NVDA check are listed for RM-10); `journalStickyCss.test.ts` expectations.

### RM-6b Journal editor in combined tool states (priority 4; page-level)
Owner: Codex (D-461)
- Scope: verify and, where needed, adjust the journal with the RM-5 placements; close the R4-1 open target.
- Closes: DF-04 (journal), REQ-JRN-2, REQ-ADAPT-2 (journal), R4-F05 "960x600 combined NOT MET".
- Files: `web/pages/Journal.tsx` (only if needed), journal CSS, `e2e-geometry/journal.spec.ts`, `qa/fieldSizing.spec.ts`; `known-gaps.json` (remove DF-04).
- Acceptance (G4): complete journal lines fully visible above the sticky action bar at first paint, scroll 0, two-line mock: 1920 and 1366 in S0, S1, S2, S3 = 2/2; 960x600 in S0, S1, S2 >= 1 (was 0 in S1/S2) and Save fully visible; 960x600 S2 header <= 134 EN / 138 AR (was 201/208), date 168 +-2 where the row allows (R4 REGRESSION-SPEC); description editable end to end with 500 characters.
- Effort: S..M. Risk: the R4 960x600 header target may be infeasible with the column open; if so the conflict is reported once to the owner with measured numbers (CLAUDE.md conflict rule), not silently relaxed.

### RM-7 Semantic field sizing on every eligible screen (priority 5; page-level batches, after the RM-3 guard)
Owner: Codex (D-461)
- Scope: give every `<Field>` on eligible screens a role (XS/S/M/L/XL/Fluid, `ui/fieldSizing.ts`) or a recorded exception; 71 of 379 uses had a role at the audit (batches 1..3, PRs 512, 513, 519, are part of that count or after it: recount at slice start). An eligibility test scans `web/pages/*.tsx` and fails on a `<Field>` without `size` and without an exception comment naming the reason. Batches (disjoint files):
  - RM-7a accounting masters: `ChartOfAccounts.tsx` (18), `CashAccounts.tsx` (10), `CashTransfers.tsx` (7), `CostCenters.tsx` (5), `Currencies.tsx` (2), `ExchangeRates.tsx` (6), `FiscalYears.tsx` (5), `Numbering.tsx` (3), `Branches.tsx` (5), `Warehouses.tsx` (6), `CostCenterPolicies.tsx` (2).
  - RM-7b parties and inventory: `Parties.tsx` (10), `PartyRoles.tsx` (9), `PartyApprovals.tsx` (3), `InventoryUnits.tsx` (4), `StockBalances.tsx` (12), `NegativeStock.tsx` (5), `NegativeExceptionPanel.tsx` (3), `StockAdjustmentPanel.tsx` (8), `InventoryAccounting.tsx` (3).
  - RM-7c settings, policies, imports and reports: `Imports.tsx` (17), `AttachmentRetention.tsx` (15), `ApprovalPolicies.tsx` (11), `FlowModePolicy.tsx` (5), `LedgerReports.tsx` (12), `FinancialStatements.tsx` (9), `CashMovementReport.tsx` (3), `FiscalClosing.tsx` (2), `Settings.tsx` (4), `Notes.tsx` (4), `AttachmentsPanel.tsx` (2), `History.tsx` (1), `StatementMapping.tsx` (1).
  - Excluded (exceptions to record): `Login.tsx`, `MfaStep.tsx`, `Security.tsx`, `Profile.tsx` (centred auth/account cards), and the remaining `<Field>` uses in pages already adopted (recount).
- RM-7c status (reconciled 2026-12-10, GitHub state checked by the closeout):
  - RM-7c-1 PR #608 MERGED: company settings, Flow Mode Policy, Approval Policy editor.
  - RM-7c-3 PR #688 MERGED: `LedgerReports.tsx` (12), `FinancialStatements.tsx` (9).
  - RM-7c-4 PR #690 MERGED: `Imports.tsx`, `FiscalClosing.tsx`.
  - RM-7c-5 PR #691 MERGED: `AttachmentRetention.tsx` (partly, see Low follow-up 1), `AttachmentsPanel.tsx`, `Notes.tsx`, `History.tsx`, `StatementMapping.tsx`.
  - RM-7c-6 PR #692 OPEN, NOT MERGED: code approved at 29ea0345 by the independent review; the live head f63600db adds merges of main and the owner-authorized DF-05 pin commit a44a39c0 after that approved code head, so 692 still needs its exact-head gates and the owner label `ci-change-approved` before any merge (the DF-05 pin touches protected `known-gaps.json` and its test).
  - RM-7c-2 (PR #708): `CashMovementReport.tsx` 3 of 3 Fields now roled (account L, From and To S); evidence `docs/QA/design-fidelity-audit/evidence/rm-7c-2/`.
  - RM-7c-7 OPEN (Medium, pre-existing, found by the PR 692 review, tracker row RM-7c-6-G4): G4 editing visibility for the sealed existing commercial document at 960x600 (AR and EN, with and without calculator, Learning Mode, Information Panel): the identity header, seal metadata and Totals use about 540 px of the 600 px window, so the first line row is not visible without scrolling the page (the sticky Save/Cancel bar stays visible). Same on main, not caused by PR 692. Required: a compact summary or collapsible header so at least one line row is visible at 960x600 in both locales and every tool state. Evidence: `docs/review-records/PR-692-review.md`.
  - RM-7c-8 FIXED in the RM-7c-8 PR (was Medium, pre-existing): the cash movement result table at 960x600 was 201 px (AR) / 304 px (EN) wider than its 654 px wrapper, hiding Debit, Credit and Running balance with no cue. Fix with existing mechanisms only (no CSS, no shared component change): columns reordered to Date, Number, Debit, Credit, Running balance, Source, Description (amounts before description); the 12rem description minimum of PR 495 M2 is untouched. Measured at 960x600: the three amounts fit inside the wrapper in both locales (EN needs 620 px, AR 568 px of 654); Source and Description scroll inside the wrapper (keyboard-focusable named region, partial cell shows as the cue). At 1366 and 1920 the whole table fits. Evidence `docs/QA/design-fidelity-audit/evidence/rm-7c-8/`; tests: jsdom column order and cell order (AR+EN), Playwright `e2e-qa/cashMovement.spec.ts` (amount cells inside the wrapper at 960 and above, wrapper tabindex).
  - Low follow-ups (open, none blocks): (1) the retention record picker and the attachment picker have no size roles; (2) PHONE-X wraps after the hyphen at stocktake 1366x768; (3) the Lines table at 960 has no `tabindex` and accessible name on its scrolling region; (4) an axe heading-order finding. The cash movement 960x600 result table is tracked as RM-7c-8 (Medium), not as a Low.
- Closes: DF-05, REQ-FIELD-1, R4-F05 master forms, D-447 "semantic field sizing applied consistently"; backlog item 8.
- Classification: page-level (the shared mechanism exists: `ui/Field.tsx`, `ui/fieldSizing.ts`, role CSS).
- Acceptance (G6, at 16 px root): wrapper widths XS 72..128, S 144..208, M 192..352, L 256..480, XL 320..672, Fluid >= 256 and <= 1024; no unroled input wider than 352 px on an operational screen at 1920; label and full value editable (no `maxlength` added, values never trimmed); AR and EN; 960x600 rows wrap on the role minimum (existing container rules) with no horizontal scroll; per-screen numbers in the PR for one representative form per page.
- Tests: eligibility unit test (static scan), per-batch geometry spec, existing `qa/inventoryFieldSizing.spec.ts`, `qa/pricingFieldSizing.spec.ts`, `qa/taxFieldSizing.spec.ts` unchanged and green.
- Effort: M per batch. Risks: role choice per field is a judgment (use the value's real length: codes XS/S, dates S, names M/L, descriptions Fluid; the reviewer checks each against the R4 role table); bilingual name pairs and pickers keep their explicit cases (R4 checklist "Shared implementation ownership").

### RM-8 Remaining approved Revision 3/4/5 discrepancies (priority 6)
Owner: Codex (D-461)
Each sub-slice starts with a fresh check of `main` (P-5), names its requirement rows, and carries the same gates. Sub-slices that need an owner decision stay BLOCKED and are skipped (CLAUDE.md OPEN-decision rule).

| Sub-slice | Scope | Requirement | Depends | Files (indicative) | Acceptance | Effort |
|---|---|---|---|---|---|---|
| RM-8a | Baseline recorded: 0 of 24 first-paint samples fit one complete row above the action bar | R4 tracker remaining item 3; R4-F11 | RM-5 merged | Workbook QA and [evidence](evidence/rm-8a/) | Production corrections tracked below | measured |
| RM-8a-1 | Stocktake editor first-paint fit | RM-8a baseline | RM-5 merged | `workbookStocktake.spec.ts` | Header, first complete row and actions measured in S0–S2 across three viewports in AR/EN | [Verification](evidence/rm-8-dec14/) |
| RM-8a-2 | Stock Documents editor first-paint fit | RM-8a baseline | RM-5 merged | `workbookStock.spec.ts` | Same first-paint target as RM-8a-1 | [Verification](evidence/rm-8-dec14/) |
| RM-8a-3 | Commercial Documents editor first-paint fit | RM-8a baseline | After Stocktake and Stock patterns are verified | `workbookCommercial.spec.ts` | Same first-paint target as RM-8a-1 | [Verification](evidence/rm-8-dec14/) |
| RM-8a-4 | Cash receipt and payment editors, list and History | Owner-approved bilingual cash voucher reference | R4-7d and the approved 2026-12-14 reference | `CashVouchers.tsx`, `workbookCash.spec.ts` | Header, first complete row, actions, list and History verified in AR/EN at three viewport sizes | [Review evidence](evidence/ui-f1-f6/#f-4--cash-voucher-editor-design-reference) |
| RM-8b | Chart of accounts, parties, stock balances, cheque register and import history first row | REQ-ADAPT-2, R5 ACCEPTANCE A; audit P4 | RM-3 | Shared filters, compact cheque filters and dedicated list geometry cases | Full first data row visible at 960×600 in S0 and S2 in AR/EN | [Verification](evidence/rm-8-dec14/) |
| RM-8c | One shared record-header pattern check across the merged R4-7 headers (D-400 compaction) | R4 tracker "Remaining" item 4 | RM-8a | shared header component in `packages/ui` if extracted | identical header geometry rules on the four screens (+-2 px per role) | S..M |
| RM-8d | Tab strip and shared components re-measured after width removal (R4-F10 regression at 1920 operational width) | R4-F10, R4-6 | RM-3 | `e2e-qa/tabStrip.spec.ts` and `e2e-geometry/check-tab-strip-run.cjs` already run in the geometry workflow on main | Active tab fully in view after resize, direction and text-size changes at three viewports | [Verification](evidence/rm-8-dec14/) |
| RM-8e | Revision 5 shell and command remainders that have a UI surface and no owner block: R5-2b remainder (snapshot contract, read-only refresh), R5-3b remaining screens, R5-4a full QAT (beyond the palette pins), R5-B3 remaining filters, R5-B4 routine import wizard, R5-B6 history/error views | R5 tracker section 0 and 3 | none from this roadmap (independent features); geometry gate applies | per R5 tracker slice plan | per R5 tracker acceptance + G3..G7 on each new surface | per R5 tracker |
| RM-8f | BLOCKED / DEFERRED, listed so they are not lost: R4-F12 density (D1), R4-F13 page sizes and tab memory (D2, D3), R4-F14 deferred screens, R5-3a Tools/Window menus (D-408), R5-4b server key (backend review), R5-5b shortcuts (section 8 evidence first), R5-6a..6c workspace tabs, R5-B5 blank template (backend decision), R5-C3 read-only pilot (own plan), R5-C4 / R5-S7 (DEFERRED, Phase 3.27), R5-OD3..OD5 | trackers | owner or prerequisite | none | n/a until unblocked | n/a |
| RM-8f-F6 | Cross-device display and report-tab preferences | F-6 and review M-6 | Backend preference registry and contract approved and merged by Claude | Preference registry, server contract and frontend store | Synchronize only supported display values and allow-listed report tab IDs per authenticated user. Preserve explicit deep-link precedence, reset semantics, account isolation and compact defaults. Device-local keys remain on disk after sign-out under that account's profile. | BLOCKED |
| RM-5-F3 | Information Panel dynamic height with or without Calculator | Owner-approved F-3, 2026-12-14 | Available workspace height and the measured tool bay | Shared tool column | Complete content when the budget permits, accessible end-of-content scrolling at shorter heights, Calculator reachable and the panel remeasures on viewport and tool changes | [Browser evidence for independent review](evidence/ui-f1-f6/#f-3--responsive-information-panel-height) |
| RM-8h | Floating calculator moves and resizes, minimizes to a movable title bar, restores its geometry and switches docks without losing the session | Owner calculator enhancement, 2026-12-07; [reservation #559](https://github.com/salem2020s/hasm/issues/559#issuecomment-7482425289) | RM-5 and RM-6b merged; DF-02 protected closure separately authorized | Calculator host/panel/window, local preferences through the existing store, calculator CSS and QA | In AR and EN at 2560×1440, 1920×1080, 1366×768 and 960×600, pointer and keyboard movement keep the window bounded, resizing preserves usable controls, restore recovers size and position, and editor width/height remain unchanged while floating or minimized. Verify touch, all dock transitions, local preferences across reload, exact session result/history and opted-in insertion. Keep RM-8g and native release acceptance open. **Amended by D-497 (2026-12-08):** the dock transitions are side <-> floating only (no bottom dock). | M |
| RM-8g | SUPERSEDED by the unified calculator (D-497, owner decision 2026-12-08, issue 631; NOT verified closed): the unused band beside the bounded bottom calculator in the journal combined state existed only because of the desktop bottom dock, which is removed | D-446 and RM-6b re-review of PR #586; D-497 | RM-5 and RM-6b (merged) | Calculator host, calculator CSS, WorkspaceFrame consumers | The bottom dock and its reserved band no longer exist: verified in AR and EN at 1920x1080, 1366x768, 960x600 that no band remains in S0/S1/S2 and that both journal lines and Save stay visible ([evidence](evidence/rm-8h-unified/)). Independent review pending. | M |
| RM-8h-M2 | Default position of the floating calculator covers the Branch field at 960x600 and the Debit/Credit columns at 1366x768 in both locales (review of PR 603 round 4, Medium M2; D-477 says a non-covering default is preferred, not mandatory) | After PR 603 (RM-8h floating calculator, open) merges | Claude (ownership of issue 631 transferred by the owner 2026-12-08; unified calculator D-497); branch `chatgpt/rm-8h-m2-8g` incl. ChatGPT commits 7980d840 and aa8fc203 | `WorkspaceFrame` calculator default placement | Default floating position leaves the primary entry fields uncovered at 960x600 and 1366x768, AR and EN; user-moved position still preserved Resolved by BOTH the side-dock default (the calculator never covers entry fields) and the floating default position; evidence under [rm-8h-unified](evidence/rm-8h-unified/); open until independently reviewed. | S |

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
| RC-1 reference mapped onto existing code | PR 534 (D-446/D-447, v1.0 mapping superseded), RM-4, RM-5 | RM-6b, RM-8a |
| RC-2 conflicting references | PR 534 (owner decisions recorded), RM-1 (trackers reconciled) | none |
| RC-3 deviations recorded locally | PR 534 (DF rows, DoD), RM-1 (RM rows), RM-2 (gaps pinned, new gap needs a register row) | every slice's tracker row |
| RC-4 functional-only acceptance | RM-2 (G2..G7 in CI), PR 534 template | numbers in every PR |
| RC-5 geometry tests not gates | RM-2 | specs per slice |
| RC-6 review against intent | PR 534 template and DoD; RM-2c (only on a separate owner instruction) | every review record |
| DF-03 global cap | RM-3 | RM-7 field roles per page |
| DF-05 equal stretched tracks | RM-3 guard (`.fields` max track) | RM-7a/b/c |

## 7. Risks across the roadmap

1. PR 534 not merged, or RM-2 delayed: later slices would merge without a CI-enforced fidelity gate. Mitigation: RM-3 onward wait for RM-2; if RM-2 stalls, report once; never merge a UI fidelity slice gated only locally unless the owner accepts that interim state (escalation, not an agent decision).
2. `app.css` contention: without RM-2b, lanes A/B/C serialize and the schedule stretches by about the sum of their CSS work. RM-5 waits for both RM-4 and RM-6a in any case.
3. Preference migration of the calculator placement (`docked` -> `side`) changes behaviour for existing users; it follows D-446 (side default), but a user-visible notice is not added unless the owner asks.
4. 960x600 is tight in the references too (R3 shows 1/3 journal rows; its bottom option 0/3): targets are ">= 1 complete row and Save", not the reference's row count; if a target proves infeasible it goes to the owner with numbers.
5. Hosted-runner geometry differs from Windows WebView2 (fonts, scrollbars): tolerances only for platform differences; native evidence separate (G8).
6. Removing the cap at 1920 may expose layout defects on screens without geometry coverage: RM-3 defaults unknown routes to `bounded`; RM-9 runs every screen.
7. Tracker drift (P-5 shows rows already stale on the day of writing): each slice re-reads `main` and the REST PR list before starting.

## 8. Review requirements (all slices)

The independent reviewer is a separate Claude agent or session that receives the full diff against `origin/main`, opens the references of section 2 (lab source and the package PNG/PDF evidence) and the PR's production screenshots personally, reruns the geometry spec on the exact head, and records in the design-fidelity section of the review record: references opened (paths), image pairs, measured numbers versus the acceptance table, and a verdict. A documented deviation is not an accepted deviation; a green CI run and generated screenshots are not proof of fidelity. Every Critical, High and Medium finding is fixed before merge (CLAUDE.md per-task rule); Lows are fixed or recorded. RM-2 relies on the owner's geometry/visual gate authorisation (OWNER-2026-12-05-DESIGN-FIDELITY) and only within it; RM-2c and any other change to CLAUDE.md, `tools/verify/**`, `.github/required-checks.json` or `verification.yml` needs its own explicit owner instruction and is never self-merged without it.

## 9. Outstanding requirement tracker (nothing here is implemented, verified or accepted)

Status vocabulary: NOT STARTED; PARTIAL (some code exists on `main`, the gap is named; this is not a claim of completion); BLOCKED (owner decision or prerequisite); DEFERRED (owner or package); OPEN-PROCESS (a governance or record item).

| Req / item | Source | Gap | Slice | Status |
|---|---|---|---|---|
| D-445..D-447 records, register row, DoD file, template section, DF-01..DF-09 rows | governance (PR 534) | on `main` since PR 534 (`66d0f780`) | PR 534 (not this roadmap) | RESOLVED (PR 534 merged; was open at `df387daf`) |
| Tracker staleness (P-5), RM rows | trackers | rows stale | RM-1 | NOT STARTED |
| DF-09 untracked gaps | audit | rows added by PR 534; closes only when DF-01..DF-08 are corrected and verified | RM-1..RM-9 | OPEN |
| DF-08 browser geometry and visual QA in CI | audit, governance | `ui-geometry` already runs in CI. The separate `e2e-qa` suite runs via `qa:screens` outside workflows. | RM-2; protected-workflow follow-up | OPEN for `e2e-qa`, pending explicit owner authorization |
| Review-record design-fidelity check in `tools/verify` | DoD | template only | RM-2c | BLOCKED (separate explicit owner instruction) |
| D-447 (2) cap removed on operational screens / DF-03 / REQ-WIDTH-1..4 | owner 2026-12-05 | `--content-max` on every screen | RM-3 | NOT STARTED |
| D-447 (2) bounded widths for settings, dialogs, simple forms | owner 2026-12-05 | no per-screen policy | RM-3 | NOT STARTED |
| D-447 (2) adaptive with calculator + Learning + Info + navigation | owner 2026-12-05, REQ-ADAPT-1/2 | width-only engine, bottom ignored | RM-4 | DONE in PR 546 (browser, mock; RM-4-EVIDENCE.md): tool column + bay, height-aware bottom, drawer fallback; calculator compaction RM-5; native NOT VERIFIED |
| D-446 (1) side-docked compact calculator default / DF-01 / REQ-CALC-3, -5 | owner 2026-12-05 | no side dock | RM-5 | NOT STARTED |
| D-446 (1) floating preserved and usable / DF-02 | owner, REQ-CALC-1 | float only above ~1672 px windows | RM-5 (needs RM-6a) | PARTIAL (float exists) |
| D-446 (1) bottom optional, not default | owner | bottom is the only dock | RM-5 | NOT STARTED |
| D-446 (1) switching preserves state | owner | docked/floating switch preserves it; side placement absent | RM-5 | PARTIAL |
| D-446 (1) essential controls visible, no clipping | owner, audit fact 2 | box 215..231 px in a 200 px region | RM-5 | NOT STARTED |
| D-446 (1) exact decimal arithmetic, explicit insertion preserved | owner | must not regress | RM-5 | PARTIAL (exists; preservation to be proven by the slice) |
| DF-04 / REQ-JRN-2 / REQ-ADAPT-2: journal row + Save at 960x600 with tools | audit, R4, R5 | 0 of 2 lines | RM-4, RM-6b | RM-4 DONE with deferral (PR 546: the calculator costs no line; the shared height rule is met); RM-6a/RM-6b OPEN: complete lines above the Save bar at 960x600 with the column open are AR 1 / EN 0 (target >= 1; ratchet in `e2e-qa/toolColumn.spec.ts`) |
| Tool column ends at its content height (R3 rail: full height) | R3 `adaptive.css` `#rail` | column height = content, capped by the viewport | RM-8 (candidate) | NOT STARTED (follow-up of D-458) |
| Tool column title "Side panel" (R3: "Workspace tools") | R3 `adaptive.js` rail bar | generic region title | RM-5 / RM-8 | NOT STARTED (follow-up of D-458) |
| Tool column width by splitter (R3: 240..640 slider "Panel width") | R3 `adaptive.js` `prefs.width` | splitter only | RM-8 (candidate) | NOT STARTED (follow-up of D-458) |
| Navigation 240 px (R3 182 px) | R3 `adaptive.css` `--navw` | 240 / 56 | RM-8 (candidate; owner decision if it changes the shell) | NOT STARTED (follow-up of D-458) |
| R5 tool column 205 / 170 (R3 320 adopted) | R5 `Lab/lab.css` `.workspace` | 320 | RM-8 (owner choice between R3 and R5) | NOT ADOPTED (recorded in D-458) |
| DF-06 / REQ-JRN-3: lines reflow | R3 reference | fixed 52rem | RM-6a | NOT STARTED |
| REQ-JRN-1: header <= 134 EN / 138 AR at 960x600 combined | R4 REGRESSION-SPEC | 201 / 208 | RM-6a, RM-6b | NOT STARTED (1366 closed part met per R4-1 evidence; re-verified in RM-6a) |
| DF-07 table body cap | audit | impact not measured with real row counts | RM-6a | NOT STARTED |
| DF-05 / REQ-FIELD-1 / R4-F05 master forms | R4 checklist P1, D-447 | 71 of 379 roled at audit; batches 1..3 merged since | RM-3 guard, RM-7a/b/c | PARTIAL |
| R4 remaining 3: document headers at 960×600 | R4 tracker | Historical baseline retained. Fresh workbook verification for RM-8a-1/2/3 and cash voucher evidence for RM-8a-4 | RM-8a-1 through RM-8a-4 | REVIEW CANDIDATE |
| R5 ACCEPTANCE A: first business row reachable at 960x600 on lists | R5 | Chart geometry retained. Fresh list checks cover parties, stock balances, cheque register and import history | RM-8b | REVIEW CANDIDATE |
| R4 remaining 4: shared record-header pattern | R4 tracker | per-screen compaction | RM-8c | NOT STARTED |
| R4-F10 tab strip at new widths | R4 | Tab-strip spec and executed-case verifier included in the geometry job on main | RM-8d | IMPLEMENTED ON MAIN |
| R5-2b remainder (snapshot contract, refresh) | R5 tracker | contract not done | RM-8e | PARTIAL |
| R5-3b contextual bindings, remaining screens | R5 tracker | 21 Refresh registrations across 20 modules. Fifteen existing list New actions now register with the same screen conditions | RM-8e | REVIEW CANDIDATE |
| R5-4a Quick Access Toolbar beyond palette pins | R5 tracker | Compact toolbar and ordered overflow, three workspace defaults and device-local customization. Server preference remains R5-4b | RM-8e | REVIEW CANDIDATE |
| R5-B3 owner and reviewer-queue filters | R5 tracker | adapter filter merged (476) | RM-8e | PARTIAL (reviewer queue needs a backend slice) |
| R5-B4 routine import wizard | R5 tracker | Wizard on main. Approved File → Import fixture follows the wizard | RM-8e | IMPLEMENTED ON MAIN, FIXTURE IN REVIEW CANDIDATE |
| R5-B6 history and error-report views | R5 tracker | History and per-batch data error report exist on main using the authorized rows endpoint with status and pagination. Cross-batch reports require a contract | RM-8e | PER-BATCH IMPLEMENTED, CROSS-BATCH BLOCKED |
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

The [UI modernization batch verification record](evidence/ui-modernization/README.md) tracks work on `codex/ui-modernization`. It includes the registered branch baseline, the RM-8e quick commands, import flow and error report, the shared table scroll rollout, and the remaining contract and owner decisions. The table above describes the earlier reconciliation baseline. The batch record carries the current measured results.


## Addendum (lead, 2026-12-05, after PR 534 merged)
- RM-2: the initial `known-gaps.json` entries cite OWNER-2026-12-05-DESIGN-FIDELITY; an agent never writes a register row to admit a new gap (only the owner does).
- RM-2 is delivered as two stacked PRs (job first, then the required-check wiring) because `ci-guard` refuses adding a job and its manifest entry in one PR (D-448); the job lives in its own `ui-geometry.yml` because the self-hosted twin test requires job-for-job mirroring of `frontend.yml`.

## Addendum (lead, 2026-12-06, D-461)
- Slice ownership: RM-5, RM-6a, RM-6b, RM-7 (a/b/c) and the applicable RM-8 sub-slices are transferred to Codex (owner directive 2026-12-06; `docs/COORDINATION.md`, `docs/CODEX-HANDOFF-2026-12-06.md`). Claude reviews and merges. The dependency order, acceptance numbers, gates and tracker rows above are unchanged; a Codex slice updates its own tracker rows only. RM-6a was not started on a branch (its earlier Claude author was stopped before pushing). Status of every row in section 9 stays as written until a slice merges with verified evidence.

## Open tracker row: design-fidelity review F-B / Wave 3 follow-up M2 (added by the F1-F6 takeover, 2026-12-14)
| ID | Requirement | State | Slice and owner |
|---|---|---|---|
| UIF16-F-B (Wave 3 M2) | Arabic cheque detail at 1366x768: the transition table and the register's last column are cut without a visible horizontal rail; compare fitting or reflow against the shared keyboard-accessible rail (`TableViewport`) and verify at 960x600 and 1366x768 in AR and EN | OPEN, not fixed in the takeover (needs a layout decision, not a small CSS rail fix) | RM-8b follow-up slice for the cheque/receivables read screens; owner: Codex when usage resumes 2026-12-19; evidence needed: AR/EN screenshots at the three sizes plus a geometry assertion in `chequesReceivables.spec.ts` |
| UIF16-F-C | `.workspace-tabsection` carries `tabindex=0` always (also when it does not overflow, an extra tab stop); `toolColumn.spec.ts` L3-CLIP currently asserts it | OPEN (Low); make it conditional on overflow and update that assertion in the same change | RM-5-F3 follow-up, Codex |
