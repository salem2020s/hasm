# Final UI regression record, 2026-12-10

Bounded UI closeout (branch `ui/rm-7c-closeout`). This record states what was verified, how, where the evidence is and what remains. Nothing here is claimed beyond what was executed or what a committed document records. Layers are kept separate: source/jsdom, browser (mock API), real backend, native.

## 1. Screens and PRs covered
| Item | State | Verification |
|---|---|---|
| RM-7c-1 settings, Flow Mode, approval policies (PR 608) | merged | not re-verified here; `e2e-qa/settingsPolicyFieldGeometry.spec.ts` exists in the QA suite |
| RM-7c-3 ledger reports, financial statements (PR 688) | merged | review record `docs/review-records/PR-688-review.md` read; jsdom role tests in the full vitest run below |
| RM-7c-4 imports, fiscal closing (PR 690) | merged | `imports.test.tsx`, `importMapping.test.tsx`, `fiscalclosing.test.tsx` in the full vitest run |
| RM-7c-5 retention, attachments, notes, history, mapping (PR 691) | merged | `attachments.test.tsx`, `notes.test.tsx`, `retention.test.tsx` in the full vitest run |
| RM-7c-6 commercial documents (PR 692) | OPEN, NOT merged | code approved at 29ea0345 by the independent review; the live head f63600db adds merges of main and the owner-authorized DF-05 pin commit a44a39c0 after that approved code head, so 692 still needs its exact-head gates and the owner label `ci-change-approved` before any merge; review `docs/review-records/PR-692-review.md` read, not re-run here |
| RM-7c-2 cash movement report (this PR) | this PR | `evidence/rm-7c-2/README.md` |

## 2. Executed in this closeout (PR head on main a9197632)
| Check | Result |
|---|---|
| `npm run typecheck` (workspaces and e2e) | pass |
| `npm run build` | pass |
| `node tools/verify/check-qa.js` | OK |
| `node tools/verify/check-docs.js` | passed |
| vitest web | first full run: 2843 passed, 1 failed: `journalAssistLatency.test.tsx` (wall-clock timing test); alone it failed once and passed twice; neither it nor the journal editor is touched by this PR. Treated as a timing flake under load; NOT a clean full-suite pass |
| vitest api-client | 114 passed (3 files) |
| vitest ui | 442 passed (26 files) |
| Playwright smoke suite (`playwright.config.ts`, mock API, system Chrome via a temporary uncommitted config) | 339 passed |
| `npm run test:geometry` (`QA_CHROMIUM_PATH=/usr/bin/google-chrome`) | 24 passed on this head. The DF-05 commercial pin on main is still 3 and the commercial page is unchanged here, so the 2 DF-05 commercial failures seen on PR 692 do not occur; pin and `known-gaps.json` untouched |
| `e2e-qa/cashMovement.spec.ts` on head and on main | 8 passed each |
| Tauri build | NOT RUN (no toolchain here; shared frontend only, no native or adapter change) |

## 3. Evidence locations
- Per-slice evidence: `docs/QA/design-fidelity-audit/evidence/` (rm-7a, rm-7b, rm-7c-settings-policies, rm-7c-2, rm-8d, rm-8e-import-history, rm-8h, rm-8h-unified, ui-* and others); PR review records `docs/review-records/`; gate definitions `docs/DESIGN-FIDELITY-DOD.md`; geometry gate `src/frontend/e2e-geometry/` (`known-gaps.json` is protected).
- Layers in the repository: source and jsdom (vitest, AR and EN); browser with the in-memory mock API (smoke `e2e/`, QA screens and per-screen specs `e2e-qa/`, geometry gate `e2e-geometry/`, axe scan `e2e-qa/axe.spec.ts` with a narrow versioned baseline); real backend (`e2e-fullstack/specs`, 11 specs, CI job `e2e-fullstack` named in `.github/required-checks.json`; NOT run in this closeout, its status is each PR's hosted result).

## 4. Remaining items
1. Native Windows/Tauri acceptance: NOT VERIFIED. No native screenshots or native test results exist in the repository; the Tauri build was not run here.
2. Real-backend UI verification: not run in this closeout; the cash movement change is verified with the browser mock and jsdom only.
3. Accessibility: axe scans cover a representative screen set at 1366x768 and 960x600 in AR and EN with a recorded baseline; keyboard walkthroughs are partial (jsdom accessible-name assertions, some keyboard specs); manual screen-reader passes are NOT VERIFIED.
4. Combined workspace-tool states (navigation, calculator side dock, Learning Mode, Information Panel together): covered only where combined-state specs exist (journal, accounts, workbook specs, commercial list and existing document per the PR 692 review), not every screen. Cash movement was captured without tools.
5. PR 692 (RM-7c-6) is not merged: code approved at 29ea0345 by the independent review; the live head f63600db adds merges of main and the owner-authorized DF-05 pin commit a44a39c0 after that approved code head, so 692 still needs its exact-head gates and the owner label `ci-change-approved` before any merge.
6. RM-7c-7 / G4 (Medium, OPEN): sealed existing commercial document at 960x600 needs a page scroll to see the first line row (pre-existing on main).
7. Low follow-ups (open): retention record picker and attachment picker without size roles; PHONE-X wraps after the hyphen at stocktake 1366x768; Lines table at 960 without `tabindex` and accessible name; an axe heading-order finding.
7a. RM-7c-8 (was Medium): cash movement result table at 960x600 hid Debit, Credit and Running balance. Fixed in the RM-7c-8 PR by reordering columns (amounts before Source and Description, no CSS or shared change); verified with browser-mock captures head vs main in AR and EN at 1920x1080, 1366x768 and 960x600 (`evidence/rm-7c-8/`), jsdom order test and a Playwright assertion. Source and Description still scroll inside the focusable wrapper at 960x600. Re-run of the full suite is recorded in the PR description, not here.
8. `journalAssistLatency.test.tsx` is timing-sensitive (see section 2); not changed here.
9. Hosted CI on the closeout head: see the PR; nothing in this file claims it.
