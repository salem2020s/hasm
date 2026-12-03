# Current production reconciliation

Inspect and implement against **a345d666c49e57691c14f7bb48c7a9b36cee6b62**. The first lab assessment used fd97876721a557155098e41975e18946dea44bf4. Two isolated builds of the newer frontend verify which differences remain. All current measurements used synthetic data. The before/after journal comparison applies layout CSS to the same mounted form.

| Area | Implemented on the newer head | Remaining design work |
|---|---|---|
| Journal | Option A, a grouped header with status chip, shared DataTable, exact per-currency metrics and sticky actions offset by the docked workspace footer | Replace equal-width header tracks with semantic allocations. Keep the existing action bar and accounting events. |
| Commercial documents | Shared list Pagination and DataTable; unchanged Document, Lines, Links and History tab ownership | Move sealed net, tax and gross outside Document. The specimen keeps exchange rate and seal timestamps in Document. Consider combining required header and Lines separately when concrete document types activate. |
| Pagination | Real Pagination, usePagination, useLatestRequest and requireTotal in six list screens. UI offers 25/50/100/200; 50 is default. | Compose common filters, scoped search and Clear around existing paging. Reconcile any further page-size decisions with O-3. |
| Learning and assistance | Four registered per-user keys, native settings dialog, document-scoped event handling, opt-in journal guide and focusTarget for Locate | Add authorized cross-tab presentation before target focus. Retain the existing subscriptions, pause/resume and confirmations. Bank remains a lab extension. |
| Calculator and workspace | Calculator window/docking, explicit insert-target handling, history and existing workspace frame | Test surrounding layouts at measured available size and footer offset. Reuse Calculator and DataTable. |
| Contrast and preferences | --color-control-border supersedes the decorative border for controls. Existing explicit learning choices survive migration. New users default off. First-visit offers record only the existing dismissal event. | Apply production tokens to field boundaries. Keep density migration separate from learning preference migration. |

## Latest measurements

At 1366×768, tools closed, date width changed from 343 to 168 px and description from 343 to 612 px in both languages. Header height stayed 134 px EN and 138 px AR. At 960×600 combined, date width changed from 248 to 168 px. The description occupied 144 px and remained editable. Removing the wrapped header row saved 67 px EN and 70 px AR. At 1920×1080 with tools closed the description grew from 351 to 638 px. These changes preserve entered text, document identity and existing Save visibility. See verification/current-head.csv for all 24 cases.

The sealed negative USD commercial fixture retained gross −1,432.0200 and line net −1,234,567.123456 in both languages. On current main, reading gross from Lines required returning to Document. The refined specimen showed both numbers on Lines. This removes one content-tab selection for that comparison. The four cases are executable in verification/commercial.py. Gross comes from the same sealed response and uses the existing formatting function.

## Source and release boundaries

Current source anchors under src/frontend include apps/web/src/pages/Journal.tsx:305, CommercialDocuments.tsx:348, packages/ui/src/Pagination.tsx, DataTable.tsx and Tabs.tsx, apps/web/src/learning/assistant/GuidedHost.tsx, procedures.ts, calculator/calcWindow.tsx, and packages/ui/src/tokens.css. Tabs.tsx is identical across the two inspected main snapshots. The route table retains the same business screens. The 63-row tab register is regenerated against the newer source. The financial integration and human acceptance gates in acceptance.html remain open.
