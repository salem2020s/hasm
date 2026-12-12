# UI modernization follow-ups to PR #744

Based on merged main `e3b76290`. UI changes use existing endpoints and are pending Claude’s independent review. The two contract deliverables are designs.

| Requirement | Implementation or design | Evidence |
|---|---|---|
| L7 workspace tool header | The workspace title and header buttons sit above the labelled width slider. Logical layout follows the app direction. | Single-line title and width label, distinct rows, slider Home/End, and combined tool geometry exercised in both languages. |
| R5-B4 routine flow | Source, File, Mapping, Validation, Approval, Execution and Result open one stage at a time in the resumable modal. The header shows progress and Back/Continue moves focus to the active stage. The footer keeps Save and close and Cancel operation together. | Existing upload, validation, approval, application, error report and history assertions plus keyboard Back/Continue tests. |
| R5-B7 mapping | A source-first table presents a sample, editable target and transformation preview. Advanced field assignments retain defaults and multiple mappings from the same column. Actual transformed values and field issues appear only after opt-in and only for the current saved mapping with dry-run results. Pending preview displays the expected reading rule. | Arabic and English source-first table and stale-preview regression, horizontal containment down to phone, and axe checks at 960×600. |
| D1 stock movement | Warehouse subtotals cover the whole report. Items are those on the current detail page, with each subtotal calculated across all matching warehouses. | [Contract review and layout](stock-movement.md) |
| NC-S5/S6 | Bilingual notification shell, panel, source navigation and activity design. Implementation awaits the backend merge. | [Design and acceptance criteria](notification-center.md) |

## Rendered comparisons

The [PR #751 review evidence](review-751/README.md) compares the lab and the full rendered production modal at all three sizes. The comparisons below record the earlier checkpoint. The workspace header strips show the previous and current production positions at their original CSS pixel scale.

| Comparison | Arabic RTL | English LTR |
|---|---|---|
| Approved routine-import lab and production mapping at 1366×768 | [Arabic](routine-mapping-ar.jpg) | [English](routine-mapping-en.jpg) |
| Workspace tools at 960×600 | [Arabic](tool-header-ar-960x600.jpg) | [English](tool-header-en-960x600.jpg) |
| Workspace tools at 1366×768 | [Arabic](tool-header-ar-1366x768.jpg) | [English](tool-header-en-1366x768.jpg) |

Approved R5 design package (NOTE: `docs/design-enhancement/revision-5/HASM-Revision-5.zip` is not present in the repository tree, so this link is dangling; the lab was verified only from the lab halves of the review-751 comparison images and no other path is assumed) · [R3 workspace references](../ui-rec-1/reference/) · [PR #744 review comparisons](../ui-modernization/review-744/README.md)

## Local verification

- Frontend and E2E typecheck, production build, QA and documentation checks passed.
- 33 focused Web, all 442 shared UI and all 114 API-client tests passed.
- 57 rendered calculator, workspace tool column and import cases passed. Tests exercised both locales at 1920×1080, 1366×768 and 960×600, with phone import and calculator coverage. The import mapping and validation regions and the calculator passed the serious/critical axe checks included in those cases.
- 45 smoke, View menu, workspace and Web/Desktop transport parity cases passed.
- The geometry executed-run check passed all 24 cases without skips or retries.
- All four full-stack import cases passed against the production bundle, HTTPS API and disposable PostgreSQL 16, including separation of duties and apply after independent approval.
- The evidence uses Chromium on Linux. Native Windows/Tauri rendering and manual screen-reader testing were outside this follow-up.


Note on the red `Cancel operation` footer button of the import modal: it is a deliberate danger-styled button (it cancels the whole import operation, a destructive action), whereas the approved lab uses a neutral button; the emphasis is accepted by the takeover review as a documented deviation, to be confirmed by the independent design reviewer.
