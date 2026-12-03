# R4-3 evidence: error target resolution (tracker row R4-F07)

Branch `feature/r4-3-error-targets` (from `origin/main` 2290ff8a). Measured or observed in this session only; nothing here is an approved visual baseline.

## What was built
- `apps/web/src/formErrors.ts`: `createErrorRules` (per-editor rule set: tab order, field key to tab/control id/label, line columns, fallback tab), `resolveErrors`, `tabsWithErrors`, `firstErrorTab`, `focusErrorTarget` (reveals the tab with `flushSync`, then focuses the control; falls back to the tab button).
- `apps/web/src/ErrorSummary.tsx` and `.error-summary*` CSS (before the "Mobile web slice 3" marker): a group labelled "Fields to correct: n" with one button per error; a tab that is not offered gives a text entry without a link.
- Converted: CommercialDocuments, StockDocuments, Stocktakes, CashVouchers (all four local `TAB_OF` removed; CashVouchers keeps its own `tabOf` for the existing post-Save reveal). Tab `invalid` marks now come from the resolver. `Tabs` itself is unchanged.
- Skipped: CompanyDetails (route-driven tabs, no field-error list), master-data screens using `Tabs` (no field-error list or no tabs holding errors), journal editor (Option A has no tabs).
- Unchanged by design: draft, validation, capability checks, Save (complete command), revision, idempotency key; no write from a tab switch or link activation.

## Tests actually run (this worktree)
- `npm test` in `src/frontend`: web 131 files / 2233 tests passed (after the review follow-up); ui 18 files / 319 passed; api-client 3 files / 108 passed.
- New: `formErrors.test.tsx` (10: resolver ordering, fallback, tab marks; reveal + focus, accessible name, aria-invalid and description, Arabic RTL with mirrored arrows, unavailable tab, group-error fallback, repeated switching keeps values and errors, no focus move while typing) and `errorTargets.test.tsx` (3: cash voucher AR and EN, commercial document AR).
- One existing assertion changed without weakening: `commercialDocuments.test.tsx` quantity refusal now asserts the message as the field's accessible description (the message also appears in the summary, so a bare `findByText` became ambiguous).
- `npm run typecheck` (web, api-client, ui, e2e): 0 errors. `npm run build` (web): built. `check-qa.js`: OK. `check-docs.js`: passed.
- Playwright `e2e-qa/errorTargets.spec.ts`, Chrome 5 passed (the four captures plus the 390px touch-target check): cash voucher, AR and EN at 1366x768 and 960x600. It asserts Details revealed after the failed Save, Lines inactive with errors, link click reveals Lines and focuses the amount field (`aria-invalid`), the focused field and the summary inside the viewport, the draft value survives, and no non-GET request to `/cash-vouchers` is sent.

## Screenshots (opened and inspected)
`cash-voucher-error-link-*` captures: `ar-1366x768.png`, `ar-960x600.png`, `en-1366x768.png`, `en-960x600.png` (form region only, < 100 KB each). Observed: summary of 4 links above the tabs, Lines tab selected with its error mark, Details tab shows error and unsaved marks, the amount field has the focus ring and error text, RTL layout mirrored, identity fields (kind, account) and Save/Close visible. At 960x600 the focused field sits near the lower edge of the viewport but inside it.

## Review follow-up (independent review of PR 448: 2 Medium, Lows), fixed in this revision
- M1: StockDocuments now resolves Posting-tab errors with a posting rule set (`sdPostingRules`) while those errors are shown: `lines` (missing amount) opens Posting and focuses the first missing `sd-amount-<lineNo>`; `effectiveDate` and other post/reverse refusals open Posting (labelled; the tab button when no control exists). Save errors keep the Save rule set. Tests in `stockDocuments.test.tsx` (approved receipt with a missing amount; reverse refusal).
- M2: `.error-summary-link` gets `display: inline-flex; min-block-size: 2.75rem` under `(pointer: coarse) and (hover: none)` (placed before the slice 3 marker). Asserted by `errorSummaryCss.test.ts` and, measured in Chrome with touch emulation (390x844), every link height >= 43.5px in the e2e-qa spec.
- L1: for CashVouchers the Details mark (and the summary) now also appears for server field keys the rules do not know (they fall back to Details); before, such keys marked no tab. An improvement, not literally identical behaviour.
- L2: the unlinked entry says "its section is not shown here" / "قسمها غير معروض هنا" (the section is absent because of the document's state, not a statement about permission).
- L3: after a failed Save (client validation or server 400, and a missing posting amount) the summary takes the focus once (`focusToken`; `tabIndex=-1`, group named by its title); the existing alert banner is unchanged; typing never moves focus. Tested in the harness, the cash, stock and stocktake tests, and e2e.
- L4: one line wording in every summary (`form.error_summary.line`: "Line n" / "السطر n"); field labels keep their own wording.
- L5: `focusErrorTarget` finds the control inside the form root (same-id element elsewhere is ignored), same tab-button fallback.
- L6: link-level tests with the editors' own ids for StockDocuments (`sd-qty-0`, `sd-target`, `sd-amount-1`) and Stocktakes (`stk-qty-1`).

## Not met or not run
- Not run: Tauri compile/build check, real backend, native screen-reader testing, the other full-stack e2e suites. Playwright ran against the in-memory mock (the mock's hard-coded origin was edited locally to use a free port and reverted; not committed).
- Only cash voucher has a browser-level capture; commercial documents are covered by jsdom tests; StockDocuments and Stocktakes by the shared resolver tests and the unchanged existing suites.
- After a failed Save the first tab with an error is still revealed (existing behaviour) and the summary takes the focus once.
