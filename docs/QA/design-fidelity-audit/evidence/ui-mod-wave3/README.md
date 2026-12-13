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
