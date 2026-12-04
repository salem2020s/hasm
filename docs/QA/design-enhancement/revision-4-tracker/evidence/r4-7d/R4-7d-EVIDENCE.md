# R4-7d evidence: cash voucher editor, Details tab folded into the shared record header (D-406)

Branch `feature/r4-7d-cash-vouchers-adoption`. Frontend only: no backend, migration, permission, accounting, cash or save-payload change; `body()`, `save`, `act`, the submit/cancel dialogs, the idempotency key and the revision handling of `CashVouchers.tsx` are untouched. Screenshots come from `e2e-qa/workbookCash.spec.ts` (git-ignored `qa-artifacts/r4-7d`, `R47D_SHOTS` overrides); they are evidence for a reviewer to LOOK at and approve nothing. Not independently reviewed yet.

## What changed

| Before | After |
|---|---|
| Tabs Details, Lines, History; kind, account, branch/currency, status above the tabs; date, party, reference, note on Details; total on Lines | Shared `RecordHead` above the tabs: kind S, cash account M, date S, party M (help), reference S, branch/currency/status/total line, Note disclosure; tabs Lines (default) and History (saved only) |
| Action row below the tabs, not sticky | Shared sticky row (`useStickyActionBar`, `jrn-actions`): Close/Save/Submit/Cancel visible from every tab |
| Header errors mapped to the Details tab | `tab: null`: the summary link focuses the control, no tab change; header forced open while errors show; a Note error opens its disclosure; a line error still reveals Lines |
| Form had class `form-grid` | Class dropped, as in the three sibling editors (see Findings) |

No new component and no new CSS.

## Header heights (px, Playwright, production bundle, mock API, saved draft voucher, local Chromium; "before" was not re-measured)

| Size, locale | Header open | Header collapsed | New voucher header |
|---|---|---|---|
| 1920x1080 / 1366x768 / 960x600, AR | 194 | 28 | 216 |
| 1920x1080 / 1366x768 / 960x600, EN | 186 | 28 | 226 / 226 / 245 |
| Three tools docked 960x600, AR / EN | 263 / 253 | | |

At 1920 the content column is about 1100 px wide, so the reference field wraps to a second row in the header; the header is therefore two rows at every size. Collapsing moves the first line up by about 160 px.

## Findings during the slice

* The existing touch spec (`errorTargets.spec.ts`, 390x844) caught that keeping `form-grid` made the page 485 px wide once the Lines table became the default tab (the grid track took the table's min-content). Dropping the class, as the sibling editors have, fixed it.
* `Field help` on the cash account would put a button whose accessible name contains the label inside the form, so label regexes in existing tests matched two controls; the account hint therefore stays a visible hint (it states an irreversible choice anyway).
* The editor is rendered below the voucher list (unchanged layout). On a short window a NEW voucher opens below the fold; the spec scrolls the header into view first. Not changed in this slice.

## Checks the spec performs (per locale and size)

Header fields, total and Save/Cancel visible from Lines and History with no tab change; exactly two tabs; first complete line row above the bar (relative); collapse keeps input and moves lines up, chevron vertical in both directions; three tools docked keep header and bar visible and a focused line control above the bar; new voucher has one tab, the error link focuses the cash account with no tab change, party help and the Note open by keyboard, forced-colours capture; no write is sent by any of these.

## Known limits

* `workbookCash.spec.ts` runs under `qa:screens` only, not in the hosted CI.
* The unit tests were not mutation-checked.
* Tauri/WebView2 rendering is not exercised here (same bundle).
