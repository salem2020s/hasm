# UI modernization Wave 3 verification

Branch `codex/ui-mod-wave3` starts from `7d159597b61d332a3bcaaf9fce938a4b9ba9f01a`. [Consolidated assignment and reservations](https://github.com/salem2020s/hasm/issues/741#issuecomment-7670531432) · [Independent review at 0d8b9584](https://github.com/salem2020s/hasm/blob/9036c8f2cb5ebf51cc41e9aaddecfab619c396b8/docs/review-records/ui-mod-wave3-review.md)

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

## T4 · Cheque register and receivables

| Design and contract | Implementation and browser evidence |
|---|---|
| Cheque register and Due soon | Shared tabs and server paging. The list preserves its filters and page on return from detail. Overdue, today and future dates have distinct text based on the server’s result. |
| Cheque detail and history | Side panel at 1920×1080 and 1366×768. At 960×600 the modal gives Close keyboard focus and restores focus to the row on Escape. The amount has its own full-width line so large exact values stay readable beside the status, dates and history. Transitions follow the source order. The unavailable state covers the server’s `cheque_not_found` response, including a cheque outside the branch grant. |
| Open items | Explicit filters and an exact server count. A missing due date is displayed with a dash. Decimal text stays exact. Switching payable/receivable reads resets the offset. |
| Ageing | Unpaged report. Uses the server’s bands, no-due-date column and totals per currency. The report retains the draft on validation errors and removes results on refusal. |
| Authorization | Navigation and routes require the appropriate permission. Branch labels come from authorized lookups and exclude branches outside the report grant. Requests use the selected company session. Both features issue only GET requests to the read endpoints. |

Seven focused production-bundle Chromium tests passed against synthetic data. They cover the three window sizes in both locales, keyboard handling, in-page scrolling, no page-level horizontal overflow, exact decimal display, branch-only access, validation, and 403/404 at the UI boundary. [Bilingual design reference](../cheques-receivables-design/README.md) · [Merged API contract](../../../../api-contracts/cheques-receivables-read.md)

| Window | Arabic RTL | English LTR |
|---|---|---|
| 1920×1080 | [Five views and design reference](cheques-receivables-ar-1920x1080.jpg) | [Five views and design reference](cheques-receivables-en-1920x1080.jpg) |
| 1366×768 | [Five views and design reference](cheques-receivables-ar-1366x768.jpg) | [Five views and design reference](cheques-receivables-en-1366x768.jpg) |
| 960×600 | [Five views and design reference](cheques-receivables-ar-960x600.jpg) | [Five views and design reference](cheques-receivables-en-960x600.jpg) |

Cheque registration, transitions and receivables writes remain deferred. No backend changes were required. Production currently registers no eligible document types for open items, so the populated receivables views use synthetic data.

### Independent review findings

| Finding | Implementation and verification |
|---|---|
| High 1 | Report styles precede the mobile slice marker. Ageing normalizes Arabic comma and digits without a literal user-facing string. The command inventory accounts for both read screens. |
| Medium 2 | Transition times and actors stay on one line. The narrow history table uses the shared horizontal rail. Keyboard End exposes Actor and the last part of the row. |
| Medium 3 | Register amounts and ageing numbers remain whole and exact. The visible shared rail handles overflow. End exposes Total and the exact amount, and Home returns to inline start in both directions. |
| Low 4 | Ageing uses Reset / إعادة ضبط. |
| Low 5 | The party control is the existing shared SearchPicker. Its stacked search input and native result select are visible in both locales. |
| Low 6 | The shared Pagination test checks the allowed offset, exact server total, and disabled forward controls at the cap. |

| Window | Arabic RTL | English LTR |
|---|---|---|
| 1920×1080 | [Scroll evidence](read-table-scroll-ar-1920x1080.jpg) | [Scroll evidence](read-table-scroll-en-1920x1080.jpg) |
| 1366×768 | [Scroll evidence](read-table-scroll-ar-1366x768.jpg) | [Scroll evidence](read-table-scroll-en-1366x768.jpg) |
| 960×600 | [Scroll evidence](read-table-scroll-ar-960x600.jpg) | [Scroll evidence](read-table-scroll-en-960x600.jpg) |

## T4b · Cheque due notifications

The Alerts tab retains low-stock quantities and their labels alongside cheque alerts with number, bank, due status, date, and exact amount. The bell, seen action, alert digest, and company preference behavior still use the server summary. The six cases cover both languages and all three windows, including mixed rows, keyboard access, axe checks, unknown destinations, and a valid detail open. Missing and branch-refused details show the same localized unavailable message. The cheque fixture follows the held backend contract and the detail uses the existing cheque read permission and GET. [Notification Center design](../ui-modernization-followups/notification-center.md) · [Held backend contract adapter](https://github.com/salem2020s/hasm/blob/881647b583bbabf51133f093d96108ed03f88d2f/src/backend/Hasm.Infrastructure/Inbox/ChequeDueAlertSource.cs)

| Window | Arabic RTL | English LTR |
|---|---|---|
| 1920×1080 | [Mixed list and detail](cheque-alerts-ar-1920x1080.jpg) | [Mixed list and detail](cheque-alerts-en-1920x1080.jpg) |
| 1366×768 | [Mixed list and detail](cheque-alerts-ar-1366x768.jpg) | [Mixed list and detail](cheque-alerts-en-1366x768.jpg) |
| 960×600 | [Mixed list and detail](cheque-alerts-ar-960x600.jpg) | [Mixed list and detail](cheque-alerts-en-960x600.jpg) |

## V-16 · Keyboard focus above sticky actions

The shared action-bar scroll padding kept Add above Save/Cancel with the Calculator open and four serial-count rows. A new keyboard test tabs through the editor, checks that Add is fully in the viewport, and hit-tests its top and bottom edges. Existing workbook tests cover the same shared behavior on other editors.

| Window | Arabic RTL | English LTR |
|---|---|---|
| 1366×768 | [93 px clearance](v16-stocktake-ar-1366x768.jpg) | [26 px clearance](v16-stocktake-en-1366x768.jpg) |
| 960×600 | [116 px clearance](v16-stocktake-ar-960x600.jpg) | [89 px clearance](v16-stocktake-en-960x600.jpg) |

## P3 · Aggregated trial balance design

Design only, pending Claude’s merge confirmation. The shared report frame can show From / من and To / إلى with Run / تشغيل. Present the server’s currency and a summary labeled Accessible totals / إجماليات النطاق المتاح, then one row per returned company with Opening / الافتتاحي, Debit / مدين, Credit / دائن, and Closing / الختامي. Show Partial scope / نطاق جزئي in the summary and relevant rows when the contract flags it. Keep four decimal places from the exact strings. Use the horizontal rail if required. The request sends only the date range. Localize missing or invalid dates, MFA, permission failure and currency conflicts, and clear stale totals when a request fails. Resolve a returned company label only from existing authorized company data. [Draft aggregation contract](https://github.com/salem2020s/hasm/blob/18b4517b9e606c2ec7cc80a43c767aa923d277a7/docs/api-contracts/aggregation.md)

## T5 · Merged follow-ups

Reviewed the purpose paragraph in both languages on all 17 Learning Mode pages. The shared panel renders that paragraph directly without an introductory heading. Accounting and editorial sign-off are tracked independently. Academy and AI stay disabled.

The existing pinned-command dialog and routine import wizard use the approved shared layouts. The routine stages map to the existing ImportEndpoints operations for upload, stage, mapping and templates, dry run, submission and decisions, application, and status/results. The inspected client calls preserve the server’s revision requirements. No corresponding contract shape gap was found.

All 62 import QA cases and all eight pinned-command QA cases passed. The pinned dialog tests open it, reach and apply Save, and cover Arabic and English at 1920×1080, 1366×768, 960×600 and phone size. The import cases cover mapping, error reports, history, filters and contextual entry, including reduced windows.

## Real-backend handover

Claude owns the exact-head runs below. The branch-scoped browser cases above use mock transport. Earlier disposable tests stopped before their browser cases, first at `Hasm.Admin provision-company` with `Connection is not open`, then during Docker startup for lack of disk. The native preflight only started and stopped a disposable PostgreSQL instance and created its test roles. No result from those attempts constitutes real-backend validation.

| Scenario | Preconditions and role | Expected result |
|---|---|---|
| E2E-017 cheque register, due soon, open items and ageing | The official HTTPS harness provisions a disposable test company and a main branch. Sign in as an ordinary company member. Use a custom role with `company.cheques.view` and `company.receivables.view` assigned to that branch. The fixture starts with that member ungranted and the register and open-item data empty. | All four reads initially return 403. With the grant they return 200 and empty results. Register responses use `no-store`, an unknown cheque returns 404, and the real browser opens the corresponding tabs with their empty states. |
| S7 cheque alert source integration | Pair the review candidate with the held S7 backend in disposable validation infrastructure when Claude schedules that gate. Use the existing PostgreSQL integration test below. Seed overdue and due-soon open cheques on the granted branch, open cheques on another branch, and far-future or terminal cheques. Use ordinary readers with one branch grant or with no cheque permission. | The source returns the same eligible rows as Due soon, with stable IDs and exact string amounts. Other branches, terminal states and far-future records do not affect the granted reader’s result. A reader without cheque permission receives no cheque alerts. |
| S7 mixed alert browser flow | Use the same staged S7 backend and an ordinary branch-scoped cheque reader. Add a low-stock fixture the same user is permitted to see. Open the Alerts tab and exercise both accessible and inaccessible cheque IDs through the existing company session. Keep fixtures and preferences isolated per run. | The list shows both alert types, with due time and exact amount for cheques. The existing summary supplies unread counts and the digest, and opening a row does not mark it seen. The allowed link opens cheque details. A missing or branch-refused detail shows the same localized unavailable state. |

[E2E-017 scenario](../../../../../src/frontend/e2e-fullstack/specs/e2e-017-cheques-receivables.spec.ts) · [S7 integration test at the held backend head](https://github.com/salem2020s/hasm/blob/881647b583bbabf51133f093d96108ed03f88d2f/tests/integration/Hasm.Database.IntegrationTests/NotificationCenterChequeTests.cs) · [Backend responsibility transfer](https://github.com/salem2020s/hasm/issues/741#issuecomment-7671222904)

## Validation boundary

Screenshots and geometry use the production Web bundle with synthetic API responses. The local native Tauri build is **NOT RUN** because this executor lacks Cargo and cannot provision GTK 3 and WebKitGTK dependencies. Hosted `desktop-build` on the exact candidate remains mandatory. Native Windows acceptance is **NOT VERIFIED**.
