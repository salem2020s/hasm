# R4-2 evidence: sealed summary on every tab (R4-F06)

Scope: `CommercialDocuments.tsx` only (plus 3 CSS lines before the Mobile web slice 3 marker). The server-sealed net, tax and gross moved from the Document tab to a metric bar (`totals`, reusing the journal `jrn-metrics` bar) above the tab strip; exchange rate and approval/seal timestamps stay in Document (`seal-meta`). Nothing is shown when the server has not sealed (`totalGross === null`). The bar uses the existing `showAmount` / `formatCommercialMoneyText`: no new formatting, no recomputation.

## Before / after (return trips to the Document tab to read net, tax and gross)

| State | Before | After |
|---|---|---|
| Lines tab open | 1 (switch to Document, read, switch back) | 0 |
| History / Links tab open | 1 | 0 |

## Measured values (Playwright e2e-qa, Chrome; USD, tax policy 4, pricing policy 2; U+2212 is the formatter's minus)

| Field | Server payload | Shown from Lines (AR and EN identical) |
|---|---|---|
| Net | -1234.5 | -1,234.5000 |
| Tax | -197.52 | -197.5200 |
| Gross | -1432.02 | -1,432.0200 |
| Line net | -1234567.123456 | -1,234,567.123456 |

Values were identical after Document -> Lines -> Document switches; no non-GET request was sent by any tab switch. Component tests (vitest) also cover JOD, USD and JPY (4-decimal tax scale, sign kept, no cross-currency text) and the unsealed state.

Screenshots (opened and inspected, AR RTL and EN LTR): `evidence/r4-2/{ar,en}-{1366x768,960x600}.png`.

## Not met / limits

* The Cancel/Save row is not sticky in this editor (unchanged): in view at 1366x768, below the fold at 960x600 (measured: `actions-in-viewport=false`); the summary and the line net are in view at both sizes.
* In RTL the currency code renders to the left of the number (existing `showAmount` ordering, unchanged).
* Not run: Tauri compile, real backend / PostgreSQL, native accessibility.
