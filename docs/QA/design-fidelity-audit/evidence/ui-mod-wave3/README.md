# UI modernization Wave 3 verification

Branch `codex/ui-mod-wave3` starts from `7d159597b61d332a3bcaaf9fce938a4b9ba9f01a`. [Assignment and reservations](https://github.com/salem2020s/hasm/issues/741#issuecomment-7666628823)

## T1 · Shared record headers

Journal uses `RecordHead` in its existing always-open card. Cash Vouchers, Stock Documents, Stocktakes and Commercial Documents keep the shared collapsible presentation above the tabs. The identity fields use the same height by semantic control role. Whole header height depends on each form’s field count, wrapping, notes, status and seal metadata. [R4 workbook rules](../../../design-enhancement/revision-4-tracker/IMPLEMENTATION-TRACKER.md#4-workbook-screen-matrix-mapped-to-existing-screens) · [Approved journal rule and measures](../rm-6b/README.md)

The isolated production-bundle Chromium run compares new forms in each locale and size with tools closed, Calculator open, and Calculator with Learning Mode and Information Panel. Saved, collapsed, validation and first-row behavior remain covered by the workbook and Journal QA suites.

| Window | Arabic RTL | English LTR |
|---|---|---|
| 1920×1080 | [Comparisons](record-headers-ar-1920x1080.jpg) | [Comparisons](record-headers-en-1920x1080.jpg) |
| 1366×768 | [Comparisons](record-headers-ar-1366x768.jpg) | [Comparisons](record-headers-en-1366x768.jpg) |
| 960×600 | [Comparisons](record-headers-ar-960x600.jpg) | [Comparisons](record-headers-en-960x600.jpg) |

All six locale/size cases passed. All measured controls were 38 px with zero difference by role. Journal measured 134.48 px AR and 130 px EN at every size and tool state. The strips pair the confirmed main and the candidate with all tools combined. [Baseline measurements](record-header-base.jsonl) · [Candidate measurements](record-header-candidate.jsonl)

## T2 · Workspace tool column

The title, separate width row, native 240–640 slider and content-sized column were already in main. The 39 existing tool-column and calculator cases passed. Two new cases verified that the column height equals the measured header and body, and that a width of 384 px is restored after reload in both locales. At 1920×1080 with all tools open the column ended at y=899.89 AR and y=895.64 EN. The reduced-window cases verify containment and scrolling when column content exceeds available height. Navigation, default width and the R3/R5 choice remain owner decisions.

| Window | Arabic RTL | English LTR |
|---|---|---|
| 1920×1080 | [R3 and production](tool-column-ar-1920x1080.jpg) | [R3 and production](tool-column-en-1920x1080.jpg) |
| 1366×768 | [R3 and production](tool-column-ar-1366x768.jpg) | [R3 and production](tool-column-en-1366x768.jpg) |
| 960×600 | [R3 and production](tool-column-ar-960x600.jpg) | [R3 and production](tool-column-en-960x600.jpg) |

## T3 · Stock tracking

All 12 profiles passed across the confirmed main’s tracking behavior in both locales, all three window sizes, and tracking enabled and disabled. The stock document and stocktake tracking editors both sit outside their Lines scrollports. Keyboard toggling switches the stock document panel to the correct line and closes it. The stocktake Reason field retains its readable width and Tab from the Note disclosure reaches the textarea. The saved serial item is identified in the search placeholder and `PHONE-X` occupies one line in the tracking balances table. The confirmed implementation already met these criteria. [Measurements](tracking-recheck.json) · [Arabic 960×600](tracking-960x600-ar.jpg) · [English 960×600](tracking-960x600-en.jpg) · [Reviewed tracking references](../s5-tracking-ui/README.md)
