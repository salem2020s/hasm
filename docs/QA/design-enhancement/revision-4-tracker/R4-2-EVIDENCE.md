# R4-2 evidence: sealed summary on every tab (R4-F06)

Scope: `CommercialDocuments.tsx` plus a few CSS lines before the Mobile web slice 3 marker. The server-sealed net, tax and gross moved from the Document tab to a compact metric bar (`totals`, reusing the journal `jrn-metrics` bar) above the tab strip, with a visible caption "Totals (from the system)" so they are not read as live totals of unsaved line edits. Exchange rate and approval/seal timestamps stay in Document (`seal-meta`). Nothing is shown when the server has not sealed (`totalGross === null`). The bar uses the existing `showAmount` / `formatCommercialMoneyText`: no new formatting, no recomputation.

The bar adds height, which pushed the Cancel/Save row below the fold at 960x600. The action row therefore reuses the journal's shared sticky pattern (`jrn-actions`, above the workspace footer, measured height in `--sticky-bar-height`). Save/Cancel and their handlers are otherwise unchanged and the row stays outside the tab panels.

## Before / after

| State | Before | After |
|---|---|---|
| Return trips to Document to read net, tax, gross (Lines / History / Links open) | 1 | 0 |
| Cancel/Save row bottom at 960x600, Arabic (window 600) | 597.9 px on main (in view) | 600 (sticky, in view) |
| Cancel/Save row bottom at 960x600, English | 625 on main (already off screen) | 600 (sticky, in view; improved) |
| Cancel/Save visible at 1366x768 | yes | yes |
| Summary bar height (measured) | - | 31-33 px at 1366x768; 53-58 px at 960x600 (two rows) |

## Measured values (Playwright e2e-qa, Chrome; USD, tax policy 4, pricing policy 2; U+2212 is the formatter's minus)

| Field | Server payload | Shown from Lines (AR and EN identical) |
|---|---|---|
| Net | -1234.5 | -1,234.5000 |
| Tax | -197.52 | -197.5200 |
| Gross | -1432.02 | -1,432.0200 |
| Line net | -1234567.123456 | -1,234,567.123456 |

Identical after Document -> Lines -> Document switches; no non-GET request was sent by any tab switch. Component tests cover tax scale 4 over JOD/USD/JPY, the currency's own minor units when no policy is readable (JOD 3, USD 2, JPY 0), signs, the caption, the sticky action row and the unsealed state.

Screenshots (opened and inspected, AR RTL and EN LTR): `evidence/r4-2/{ar,en}-{1366x768,960x600}.png` (each under 100 KiB).

## Not met / limits

* At 960x600 the bar wraps to two rows (53-58 px) and at phone width (390 px) it wraps to about three rows (about 100 px); it was not re-measured at 390 px after the compact layout.
* In RTL the currency code renders to the left of the number (existing `showAmount` ordering, unchanged).
* The sticky action row also appears on the Document tab (same editor, same row).
* Not run: Tauri compile, real backend / PostgreSQL, native accessibility.
