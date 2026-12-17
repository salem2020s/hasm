# Q-L41 STATUS (company business date default in the remaining screens)

| Field | Value |
|---|---|
| Work item | Q-L41 |
| Responsible agent | Local agent A |
| Working branch | local/q-l41-company-date (from integration head d6a9f5368) |
| Status | DELIVERED (awaiting independent Opus review) |

## What changed
One shared hook module `apps/web/src/useCompanyToday.ts`: `useCompanyToday()` (company business date from the company time zone, D-278; UTC date while the zone is null or unknown), `useFollowCompanyToday(today, touched, apply)` (an untouched default follows the date when the zone arrives late), `useDateDefault`, `snapshotWithDate` (moves the date inside a form's dirty baseline so an untouched default never makes the form dirty), `monthStartOf`, `monthEndOf`.

Default changed from the browser/UTC day to the company date (follows the zone while untouched; a typed or loaded date is never overwritten):
- Journal entry date and the reversal-date prompt (`Journal.tsx`); cash vouchers and cash transfers (`CashVouchers.tsx`, `CashTransfers.tsx`, `cashDocs.tsx` helper removed).
- Stock documents new-document date and reverse date (`StockDocuments.tsx`), stock adjustment reversal date (`StockAdjustmentPanel.tsx`), stock balances movement range and reconciliation as-of (`StockBalances.tsx`), stocktake count date (`Stocktakes.tsx`), negative-stock period end = last day of the company month (`NegativeStock.tsx`).
- Pricing (`Pricing.tsx`) and Taxes (`Taxes.tsx`) effective dates; report default ranges (year to date) in `CashMovementReport.tsx`, `FinancialStatements.tsx`, `LedgerReports.tsx` (the "from" is 1 January of the company year; follows only while the mode is custom and the field untouched).

Not changed: every date field stays visible, required where it was, and editable; no accounting rule, no payload shape, no permission, no route. `journalGuide.test.tsx` expectation corrected from the browser-day `new Date().toISOString().slice(0,10)` to `companyToday(null)` (the fixture has no company zone, so the company date is the UTC date, D-278 (3)).

## How the server validates the journal entry date (unchanged)
The client default only changes the pre-filled date. At posting the server runs `FiscalPeriodGate.CheckAsync` inside the posting transaction (locks the period row FOR SHARE, `JournalService`), and the database re-validates; a date outside every fiscal period is refused as `no_fiscal_period`, a Final Closed period as `fiscal_period_final_closed`, a Soft Closed period as `fiscal_period_soft_closed` (unless the caller may post there). A reversal is never dated before its original (OD-FIN-A R3, D-472/D-476). None of this was touched.

## Excluded (request row)
`pages/CommercialDocuments.tsx` lines 32 and 210: request Q-L41-1 in `CLOUD-REQUESTS.md`.

## Tests (real counts)
- New: `useCompanyToday.test.tsx` (helpers, follow/touch), `journalCompanyDate.test.tsx`, and late-zone + typed-date-kept tests in `cashVouchers`, `cashTransfers`, `stockDocuments`, `stocktakes`, `negativeStock` test files (shared kit `lateZone.testkit.ts`: clock 2026-12-17T22:30Z, slow `getSettings`, zone Asia/Damascus).
- Mutation probes (each reverted; all KILLED by a failing test): journal follow-guard and touch (2), cash vouchers (2), cash transfers (2), stock documents (2), stocktakes (2), negative stock zone-follow and touch (2), hook `if (!touched)` and `monthEndOf` (2): 14 of 14.
- Web full vitest: 210 files, 3380 tests: 3375 passed, 5 failed. The 5 are the pre-existing `errorCodes.test.ts` tripwires (open requests Q-L38-2..6, unchanged by this item).
- api-client vitest: 23 files, 418 tests, all passed; `tsc -p .` exit 0.
- Web `tsc --noEmit -p .` exit 0; `npm run build` exit 0; `node tools/verify/check-qa.js` OK.

## NOT RUN
- Screenshots (both locales, three sizes): not produced; no visual change (defaults only).
- Pricing, Taxes, StockAdjustmentPanel, StockBalances and the three report screens have no dedicated late-zone test (the shared hook and the follow guard are covered by `useCompanyToday.test.tsx`; their wiring is covered by typecheck and their existing suites).
- Real-backend and native (Tauri) runs: NOT RUN.
