# RM-8a-4 Cash Vouchers editor opening and first paint

[Issue #559](https://github.com/salem2020s/hasm/issues/559), R4-7d, R4-F11 and REQ-ADAPT-2. The [R4-7d implementation reference](../../../design-enhancement/revision-4-tracker/evidence/r4-7d/R4-7d-EVIDENCE.md) calls out the previous below-list editor opening as a known gap. The comparison images use that pattern as rendered in the [RM-8a baseline](../rm-8a/README.md). The reference specifies the header, tabs and actions and supplies no independent Cash Vouchers editor artwork.

| Approved requirement | Implementation | Verification |
| --- | --- | --- |
| RM-8a-4 visible editor on open | The voucher editor opens first in the existing workspace. The list remains mounted and reachable below it. | Browser checks for creation and reading an existing draft. Six first-paint samples at 960×600 cover no tools, calculator only, and all three tools. |
| R4-7d record identity, totals and actions | Shared RecordHead, semantic field sizes, tabs, note/help and sticky actions remain. Line controls retain accessible names and use existing column headings. | Workbook tests cover keyboard access, forced colors, tab changes and validation focus. The combined state shows totals and first row. |
| REQ-ADAPT-2 state and focus | Opening saves the trigger and list scroll. Closing restores them. List filters and pagination remain usable while editing. | A populated 31-row fixture verifies preserved filter, scroll, draft, resize focus and keyboard return. Component tests include pagination while editing. |
| Existing money and permission boundaries | No change to amount parsing, currency, totals, save, submit or cancel behavior. | Focused component tests and no-write browser assertions. |

In the combined state at 960×600, the saved voucher's first row ends at 486 CSS px in Arabic and 474 CSS px in English, with the action bar starting at 545 CSS px and view scroll zero. The prior baseline row bottoms were 1227 and 1196 CSS px. Screenshots cover 1920×1080, 1366×768 and 960×600 in both directions. Browser verification uses the production Web bundle with synthetic API responses. Native Windows/Tauri and real-backend validation remain open.

Verification at base `de069bf27ca72a93549afead0970aad4d2cf5236` plus this change: 30/30 workbook Chromium tests, 72/72 focused units (voucher, screen refresh and paging), frontend E2E typecheck and CI guard. See [measurements](measurements.json).
