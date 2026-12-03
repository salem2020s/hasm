# R4-3 evidence: error target resolution (tracker row R4-F07)

Branch `feature/r4-3-error-targets` (from `origin/main` 2290ff8a). Measured or observed in this session only; nothing here is an approved visual baseline.

## What was built
- `apps/web/src/formErrors.ts`: `createErrorRules` (per-editor rule set: tab order, field key to tab/control id/label, line columns, fallback tab), `resolveErrors`, `tabsWithErrors`, `firstErrorTab`, `focusErrorTarget` (reveals the tab with `flushSync`, then focuses the control; falls back to the tab button).
- `apps/web/src/ErrorSummary.tsx` and `.error-summary*` CSS (before the "Mobile web slice 3" marker): a group labelled "Fields to correct: n" with one button per error; a tab that is not offered gives a text entry without a link.
- Converted: CommercialDocuments, StockDocuments, Stocktakes, CashVouchers (all four local `TAB_OF` removed; CashVouchers keeps its own `tabOf` for the existing post-Save reveal). Tab `invalid` marks now come from the resolver. `Tabs` itself is unchanged.
- Skipped: CompanyDetails (route-driven tabs, no field-error list), master-data screens using `Tabs` (no field-error list or no tabs holding errors), journal editor (Option A has no tabs).
- Unchanged by design: draft, validation, capability checks, Save (complete command), revision, idempotency key; no write from a tab switch or link activation.

## Tests actually run (this worktree)
- `npm test` in `src/frontend`: web 130 files / 2225 tests passed; ui 18 files / 319 passed; api-client 3 files / 108 passed.
- New: `formErrors.test.tsx` (10: resolver ordering, fallback, tab marks; reveal + focus, accessible name, aria-invalid and description, Arabic RTL with mirrored arrows, unavailable tab, group-error fallback, repeated switching keeps values and errors, no focus move while typing) and `errorTargets.test.tsx` (3: cash voucher AR and EN, commercial document AR).
- One existing assertion changed without weakening: `commercialDocuments.test.tsx` quantity refusal now asserts the message as the field's accessible description (the message also appears in the summary, so a bare `findByText` became ambiguous).
- `npm run typecheck` (web, api-client, ui, e2e): 0 errors. `npm run build` (web): built. `check-qa.js`: OK. `check-docs.js`: passed.
- Playwright `e2e-qa/errorTargets.spec.ts`, Chrome 4 passed: cash voucher, AR and EN at 1366x768 and 960x600. It asserts Details revealed after the failed Save, Lines inactive with errors, link click reveals Lines and focuses the amount field (`aria-invalid`), the focused field and the summary inside the viewport, the draft value survives, and no non-GET request to `/cash-vouchers` is sent.

## Screenshots (opened and inspected)
`cash-voucher-error-link-*` captures: `ar-1366x768.png`, `ar-960x600.png`, `en-1366x768.png`, `en-960x600.png` (form region only, < 100 KB each). Observed: summary of 4 links above the tabs, Lines tab selected with its error mark, Details tab shows error and unsaved marks, the amount field has the focus ring and error text, RTL layout mirrored, identity fields (kind, account) and Save/Close visible. At 960x600 the focused field sits near the lower edge of the viewport but inside it.

## Not met or not run
- Not run: Tauri compile/build check, real backend, native screen-reader testing, the other full-stack e2e suites. Playwright ran against the in-memory mock (the mock's hard-coded origin was edited locally to use a free port and reverted; not committed).
- Stock documents: the Posting tab's amount error uses key `lines`, so its link opens the Lines tab (where the same message is also shown), not Posting.
- Only cash voucher has a browser-level capture; commercial documents are covered by jsdom tests; StockDocuments and Stocktakes by the shared resolver tests and the unchanged existing suites.
- After a failed Save the first tab with an error is still revealed without moving focus (existing behaviour); focus moves only on link activation.
