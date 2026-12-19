# Q-L39 status

| Field | Value |
|---|---|
| Work item | Q-L39: C1 design-fidelity corrections of the Cloud audit `docs/review-records/design-fidelity-audit-q-l34-2026-12-17.md` (QL34-M1, M2, M3, M4, L1, L2; L4 not done, see below) and the C2/C3 addenda texts (`docs/review-records/c2-c3-addenda-local-review-2026-12-17.md`). M5 (entity pickers) is a separate item; L3 belongs to the CollapsibleFilters/A4 work. |
| Implementation owner | Claude Local (CLI) |
| Branch | `local/q-l39-c1-fidelity` from the integration head 0b5307b37 |
| Status | DELIVERED (head: the pushed head of the branch, see the report; independent review pending). G1 stays OPEN for Cloud; nothing here is a fidelity acceptance. |
| Environment | own `npm ci --offline` in the worktree; `node_modules/@hasm/api-client` and `@hasm/ui` resolve inside this worktree (checked). |

Incident note: the first command of this item ran in the main checkout because my previous worktree had been removed. It created a local branch there and re-ran `npm ci --offline` (same lock file). The checkout was switched back to `local/cli-master-04` (clean) and the accidental local branch deleted (never pushed). No file of that checkout was changed.

## What changed, per finding

| Finding | Change | Evidence |
|---|---|---|
| QL34-M1 | `e2e-qa/registeredReports.spec.ts` gives the six screens that load on open a valid, empty answer (opt-in `MockApi.fixtures`: cheque due alerts, commercial reconciliation, numbering register + continuity, tracking balances + expiry, the two print screens from Q-L34); stock valuation already had both codes. The spec now asserts for EVERY route that no `*-error`, `*-gated` or `*-forbidden` state is shown. | 6 Playwright tests pass; screenshots opened (list below) |
| QL34-M2 | `ReportScreen` takes `embedded` (title as H2 of the tab panel, `aria-label` instead of `page-title`); `ErrorState` takes `embedded`. The three tabbed pages render the shared `PageHeader` with the page's own title (`lwb1.op.title`, `lwb1.numreg.title`, `lwb1.trk.title`) before the shared `Tabs`; one H1 per page. | `pages/Lw16/tabbedPageTitle.test.tsx` (6 tests, EN+AR, also in the load-error state); screenshots |
| QL34-M3 | Two small API-additive shared components in `packages/ui`: `DateInput` (locale-independent text field for the ISO date `yyyy-MM-dd`, Arabic-Indic digits normalised; the native `type="date"` drew `mm/dd/yyyy` in Arabic) and `FileInput` (the native file input kept, drawn with catalogue text for the button and for "no file chosen"; `resetKey` clears a rejected file). Used by `ReportScreen` date filters (all report screens) and the statement import. New keys `lwb1.file.choose`, `lwb1.file.none`, `lwb1.date.hint`. | `DateInput.test.tsx`, `FileInput.test.tsx`, existing import tests; screenshots |
| QL34-M4 | (a) `CascadingMenu` (vertical) moves the nearest scrollable ancestor so the active item is visible after its group opens, on load and on route change (no `scrollIntoView`: another test counts that call; no movement if already visible); (b) one item rhythm: padding around the text is the same for every item (appended rule, before the slice-3 marker); (c) verified, no change needed: `CascadingMenu` already opens `ancestorKeys` at mount AND in an effect on `currentId` (existing test "the group of the current route is open from the start and opens when the route changes"). The e2e spec asserts for all 18 routes that the active item is visible and inside the sidebar's box. | `CascadingMenu.test.tsx` (new test, mutation-checked: with the scrolling disabled it fails), e2e assertion |
| QL34-L1 | Checkbox filter: the sized-field rule made a direct `input` 100% wide, so the box wrapped under its label; the box is now fixed-width beside its label, level with the other controls (field size M). | operational-reports screenshots (AR and EN) |
| QL34-L2 | `StatementFormatGuide` toggle gets a chevron (mirrored in RTL, turns down when open); `aria-expanded` unchanged. | e2e assertion of the computed transform in AR (`matrix(-1, 0, 0, 1, 0, 0)`) and EN (`none`) |
| QL34-L4 | NOT DONE (optional): the stock valuation probe knows two codes but the shared forbidden text is generic; naming them needs a new text and a probe contract change. |  |
| C2 addendum | `messages.lwb1.recon.ts`: six keys added, three retired keys removed, both languages, texts verbatim from the addendum; the review record's "168 to 171" counted file lines, the real key count per language is 94 (a test pins 94 and the absence of the retired keys). Stale-document pointers added to the C2 main file and `Q-L28-STATUS.md`. `lwb1.recon.session.close` and the existing `close.disabledHint` are separate keys (review L3). The new keys are not rendered yet (WP-C2-7 host not built). | `messages.lwb1.recon.test.ts` |
| C3 addendum | `lwb1.entity.scope_changed` reworded in both languages ("The company changed; ..."); the other entity keys were already identical. | `check-qa` OK |

## Screenshots (opened and inspected personally)
`docs/QA/design-fidelity-audit/evidence/q-l39/{ar,en}/{1920x1080,1366x768,960x600}` (162 PNG + manifest). Opened: en 1366 numbering-register (tabs under the page title, empty register with filters, header, pager; active sidebar item visible), ar 1366 bank-statement-import (translated file control, chevron disclosure), en 960 bank-statement-import, ar 1366 operational-reports (page H1 above tabs, ISO date fields with the hint "السنة-الشهر-اليوم", checkbox beside its label), en 1366 stock-valuation (both codes, designed first state, checkbox beside label), en 1366 tracking-reports (H1 above tabs, empty balances state), en 1366 cheque-due-alerts (empty list state), ar 1366 print-templates (empty library), en 1366 commercial-reconciliation, en 1366 print-standard-templates. NOT opened: the other captures of those routes (other sizes and the second locale), the nine sidebar hover images.
Observations for Cloud (not fixed, not in scope): commercial reconciliation and the print screens show kit summary values as raw text (`true`, `0`); the report filter blocks remain plain rows (L3/A4).

## Tests (all local evidence)
- Typecheck (`npm run typecheck`, all workspaces incl. e2e): exit 0.
- `packages/ui` vitest: 28 files, 461 tests passed (incl. the new DateInput, FileInput and CascadingMenu tests).
- `apps/web` vitest (full): 3353 passed, 5 failed: the five `errorCodes.test.ts` (D-310) failures that already exist on the integration head. (One run, before the CSS block was moved above the slice-3 marker, also failed `mobileFormsCss` "adds no rule outside a media query", which my CSS had caused; fixed, passes now. Two other tests, `details` and `numberPolicy` (property test), failed once under load and passed on rerun.)
- `tools/verify/check-qa.js`: OK. Production build: OK.
- `e2e-qa` registeredReports: 6 passed (ar/en x 3 sizes, 18 routes each, no error/gated/forbidden states, active sidebar item visible, chevron transform, file control texts).
- Playwright smoke (`e2e/`, one full run): 313 passed, 31 failed. The 31 are in parity (15), flow-mode (4), notes (4), server-preferences (4), widgets (3), status-bar (1): the same count as the integration head (Q-I1, desktop transport `BackendAddressGate`). The names were not diffed against an integration run in this item.
- NOT RUN: Tauri build, real-backend smoke, geometry suite, DoD tool states (calculator, learning, information panel, collapsed sidebar), keyboard path evidence, native Windows rendering, a real browser run with the Arabic OS locale for the native date control (the date field is now plain text, so the browser locale no longer affects it).

## Review round 1 (Local review `q-l39-c1-fidelity-local-review-2026-12-17.md`, 0C/0H/1M/5L)
- M1: `FileInput` keeps the native element and clears it in place through a ref when `resetKey` changes (value and shown name); test: same element, focus kept.
- L1: `DateInput` no longer sets `inputMode` (a numeric pad often has no hyphen). The native calendar picker is gone for the report date filters: a recorded trade-off for Cloud (audit row QL34-M3 direction).
- L2/L3: hint is now "Format: yyyy-mm-dd" / «الصيغة: yyyy-mm-dd»; the placeholder is the neutral pattern `yyyy-mm-dd` (DateInput default, LTR). It is not a catalogue key because identical AR/EN texts are refused by languageQa; it is a pattern, not language text.
- L4: test of all ten digits of both Arabic digit sets (U+0660..0669, U+06F0..06F9).
- L5: stray blank line in app.css removed; the 162 captures were regenerated from the committed code head 7241a7b42453357677447417b799a23bad003c25; `manifest.json` records that commit with `workingTreeDirty: false` (this evidence commit and the docs change come after it and touch no source).
- Rerun on 7241a7b4: typecheck 0; packages/ui 462 passed; apps/web 3353 passed, 5 failed (the known errorCodes D-310 set); check-qa OK; build OK; registeredReports 6 passed. (A first rerun failed languageQa on the identical AR/EN placeholder; fixed by the point above.) The Playwright smoke suite was not rerun in this round (the first round: 313 passed, 31 failed, Q-I1).
