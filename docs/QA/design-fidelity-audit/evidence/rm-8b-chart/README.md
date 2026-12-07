# RM-8b Chart of Accounts first row

[Issue #559](https://github.com/salem2020s/hasm/issues/559), REQ-ADAPT-2 and Revision 5 acceptance A. The usage-check warning stays visible in every layout. The supplemental import/template notice moves into a keyboard-operable disclosure only when the workspace opens at 640 CSS px high or less. Filters open compact at that height when there is no saved preference. Resizing keeps an open filter and its input intact.

| Approved requirement | Implementation | Rendered verification |
| --- | --- | --- |
| REQ-ADAPT-2 and R5 acceptance A | ChartOfAccounts compact first-paint layout | Bilingual row-bottom measurements without scrolling at seven viewports |
| Essential business warning | Usage limitation stays outside the optional disclosure | Both locales assert the warning is in view |
| R4 filters and focus | Existing shared filter controls and stored preferences | Keyboard toggle, retained search/filter state and focus on resize |
| R3 list density comparison | Operational first row visible with production actions and warning | R3 shows 7 of 10 rows at 960×600. This slice meets the first-row target; the reference density remains open |

[Measurements](measurements.json) include 35 synthetic accounts plus the original fixtures. At 960×600 the first row bottom moves from 732 to 538 CSS px in Arabic and from 753 to 543 CSS px in English, with scroll position zero. Two complete rows fit in each locale in the first-paint fixture. Side-by-side images use R3 artwork at 1920×1080 and 1366×768 and prior production at 960×600. [Revision 3 density measurements](../../RENDERED-GEOMETRY-EVIDENCE.md) and [Revision 5 acceptance criteria](../../../design-enhancement/revision-5/specification/ACCEPTANCE.md) supply the reference targets.

The browser uses the production Web bundle. Native Windows/Tauri and real-backend behavior remain open.

With all three tools active at 960×600, the first row ends at 559 CSS px in Arabic and 562 CSS px in English. The table overflows horizontally by 134 and 116 CSS px respectively. The shared horizontal rail remains in view and Home/End reach both ends without reducing column widths. The Arabic comparison pairs the Revision 3 combined-state reference with the current production capture.
