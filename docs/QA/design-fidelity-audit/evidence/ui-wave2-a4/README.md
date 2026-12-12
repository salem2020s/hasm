# UI Wave 2 slice 1 (A4 / RM-7c-7 / RM-8a-3): sealed existing commercial document, first line row at 960x600

Result: the requirement already holds on main 5e416322 in the default (first-paint) state; NO production source change was needed or made. The "first line row needs page scroll" row in docs/UI-UX-MODERNIZATION-BATCH.md (A4) is stale for the default state. Only the assertions were tightened.

## Measured on main 5e416322 (960x600, scroll 0, mock API, source/browser evidence only; not native Tauri)
Values: first line row bottom vs action bar top (`commercial-actions`, bar top 545, bar bottom 600). All "above bar".
| State | EN row bottom | AR row bottom |
|---|---|---|
| none (S0, header collapsed on open) | 470 | 463 |
| calculator docked (S1) | 534 | 525 |
| calculator + learning + info (S2) | 534 | 525 |
| sealed summary height (none) | 53 px | 58 px |
1366x768: EN 567 / AR 584 (bar top 683 / 703). 1920x1080: EN 567 / AR 584 (bar 683 / 703). Unchanged (no source change).
The only state where the row ends below the bar (EN 634 / AR 636) is after the user has manually expanded the collapsed record header (192 px of identity fields); that is the existing RecordHead disclosure (D-400), the body stays mounted, and collapsing it again restores the row above the bar. Making it fit expanded would need hiding information or a new interaction, so it is not done.

## Requirement-to-implementation checklist
- Complete first line row above the bar at scroll 0, 960x600, tool states none / calc / calc+learning+info, AR and EN: met by the existing RecordHead collapsed-at-open behaviour (compactInitialHeader, max-height 42rem); now asserted (S0/S1/S2 specs pre-existed; first-paint assertion added to sealedSummary).
- 1366x768 and 1920x1080 unchanged: no source change; assertions still green.
- Summary values, totals, draft, focus preserved across tab switches: sealedSummary and workbookCommercial specs green (zero writes on tab switches).
- Zero page-level h-scroll: `noOverflow` green.
- No hidden information, no new interaction: none added.

## Tests changed
- e2e-qa/workbookCommercial.spec.ts: `vp.height >= 768` guard on the first-line assertion removed; at 960x600 the test re-collapses the header the loop had expanded, scrolls to 0, then asserts.
- e2e-qa/sealedSummary.spec.ts: asserts scrollY 0 and a complete first line row above the bar at 1366x768 and 960x600 AR/EN.
Run: `playwright test -c playwright.qa.config.ts workbookCommercial sealedSummary --workers 1`: 32 passed.

## Screenshots (opened and inspected): shots/
`{ar,en}-960x600.png` (sealed, none), `{ar,en}-960x600-rm8a-S0|S1|S2.png`, `{ar,en}-1366x768.png`. BEFORE equals AFTER because production source is unchanged.
