# UI Wave 2 slice 1 (A4 / RM-7c-7 / RM-8a-3): sealed existing commercial document, first line row at 960x600

Result: the VERTICAL requirement (complete first line row above the action bar at scroll 0) already held on main 5e416322. The HORIZONTAL fit did NOT hold at 960x600 with no tool open (independent review M-1): lines table 766 px (EN) / 707 px (AR) inside a 688 px wrapper, Remove cut off, AR quantity input 31 px wide. This is fixed here (source change, below). Browser (mock API) evidence only; no native Tauri evidence.

## Root cause
The card row layout of the lines table was keyed to `@container work (max-width: 45rem)`. While no tool is docked `.workspace-main` (the `work` container) is `display: contents`, so a size query against it never matches: the card layout only ever applied with a tool docked, and with no tool the 5-column table overflowed its wrapper.

## Fix (CommercialDocuments.tsx, app.css; shared DataTable `wrapClassName`, existing S-role Field, no new colours or sizes)
- The lines wrapper is its own container (`.commercial-lines-wrap`, `container: commercial-lines / inline-size`), so the query always has a real box.
- Card layout (existing rows, same shared tokens): below 47.85rem of wrapper for a sealed document (the extra Line net column needs 766 px at its natural minimum); below 42.9rem for the editable table (which already fits at 688 px, so the new-document geometry is unchanged).
- Nothing is hidden: item, unit, quantity, line net and Remove all show; Remove becomes the existing icon button (aria-label and title keep the name) exactly as in the already approved docked state. Quantity keeps the S role width (208 px).

## Measured after the fix (960x600, scroll 0; wrapper 688 / 546 / 546; scrollWidth = clientWidth; Remove and quantity inside the wrapper)
| State | Layout | EN quantity | AR quantity | Row bottom (before fix, vs bar top 545) |
|---|---|---|---|---|
| none (S0) | card | 208 px | 208 px | EN 470, AR 463 (unchanged vertical result; re-asserted) |
| calculator docked (S1) | card | 208 | 208 | 534 / 525 |
| calculator + learning + info (S2) | card | 208 | 208 | 534 / 525 |
1366x768 and 1920x1080: table rows, geometry identical to before (EN 1366 S0 wrapper 1094, quantity 208; S1/S2 wrapper 768, quantity 68 EN / 74 AR, as before; 1920 wrapper 1648 / 1322). Asserted as table rows by the specs.
Known, unchanged: at 1366x768 with a tool docked the quantity is 68/74 px (squeezed table column, pre-existing, outside the 960x600 requirement); and after the user manually expands the collapsed record header at 960x600 the row ends below the bar (existing RecordHead disclosure, D-400).

## Requirement checklist
- Complete first line row above the bar, 960x600, three tool states, AR+EN: met (specs).
- Remove button visible, no horizontal clipping, quantity wide enough for its role at 960x600 in the three tool states, AR+EN: met (new `expectLineRowFits`).
- 1366x768 / 1920x1080 unchanged: asserted (table row layout) and shown by the screenshots.
- No page-level horizontal scroll: asserted.
- Information hidden: none (Remove is shown as an icon in the card layout, as in the docked state).

## Tests
- e2e-qa/workbookHeader.ts: new `expectLineRowFits` (bounding boxes inside the wrapper, wrapper scrollWidth <= clientWidth, page no h-scroll, quantity minimum width).
- e2e-qa/sealedSummary.spec.ts: horizontal fit at 1366x768 (table) and 960x600 (card), AR+EN.
- e2e-qa/workbookCommercial.spec.ts: horizontal fit in S0/S1/S2 at 960x600; table layout asserted for 1366x768 and 1920x1080 in the three states.
Run (one worker): `playwright test -c playwright.qa.config.ts sealedSummary workbookCommercial toolColumn pricingFieldSizing`: 81 passed; geometry config `-g commercial`: 6 passed.

## Screenshots (opened and inspected)
`before/` = main-state build (960x600 all states and 1366x768; the defect shows in `*-960x600.png` and `*-rm8a-S0.png`). `after/` = this branch: `{ar,en}-960x600-rm8a-S0|S1|S2.png`, `{ar,en}-960x600.png`, `{ar,en}-1366x768(-rm8a-S0|S1|S2).png`, `{ar,en}-1920x1080-rm8a-S0|S1|S2.png`. No BEFORE capture of 1920x1080 was taken (unchanged by construction: the CSS applies only below 47.85rem of wrapper, and the geometry is asserted).
