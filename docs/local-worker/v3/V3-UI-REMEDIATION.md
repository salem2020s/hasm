# UI inventory and implementation acceptance

ChatGPT technical management, 2026-12-15. Evidence pinned to integration f46ca8c6964dd7623cb369aa81359445fd9ee4ff, Local delivery 19d63e7c5711bd21f139f4db2b0feba40883044e. PREPARATION only: not a launch, path reservation, permission grant or exact-hash authorization. Source paths refer to the pinned integration tree. No claim of independent executed tests.

Direct source inspection of 18 page files on the pinned integration tree. 22 named page exports counted (13 Lw16, 8 Lw26, 1 Lw27), distinct from review's 20 screens and handover's 12 report units. No claim of 22 distinct routes. Literal entity filter keys below are source occurrences, not the original review's 42 *Id occurrences. Inspect shared definitions and all raw GUID cells before closing QA-08. Do not convert legitimate free-text filters like lot codes or document numbers.
| Feature file under src/frontend/apps/web/src/pages | Page exports | Entity filters identified |
|---|---|---|
| Lw16/bank-reconciliation-report/BankReconciliationReportPage.tsx | BankReconciliationReportPage | bankAccountId, sessionId |
| Lw16/commercial-reconciliation/CommercialReconciliationPage.tsx | CommercialReconciliationPage | none in scanned ID literals |
| Lw16/daily-transactions/DailyTransactionsPage.tsx | DailyTransactionsPage | partyId, branchId, warehouseId repeatable |
| Lw16/document-flow/DocumentFlowPage.tsx | DocumentFlowPage | in-path id needs scoped document context; partyId display |
| Lw16/document-movement/DocumentMovementPage.tsx | DocumentMovementPage | partyId, itemId, itemGroupId, branchId, warehouseId repeatable |
| Lw16/export-reports/ExportReportPages.tsx | StockValuationExportPage, ChequeReportPage | itemId, groupId, warehouseId, branchId, partyId |
| Lw16/inter-branch/InterBranchClearingPage.tsx | InterBranchClearingPage | accountIds repeatable |
| Lw16/numbering-register/NumberingRegisterPage.tsx | NumberingRegisterPage | branchId, fiscalYearId |
| Lw16/operational-reports/OperationalReportsPage.tsx | OperationalReportsPage | branchId, costCenterId |
| Lw16/receivables-statement/ReceivablesStatementPage.tsx | ReceivablesStatementPage, AgeingExportPage | partyId twice, branchId |
| Lw16/tracking-reports/TrackingReportsPage.tsx | TrackingReportsPage | itemId, warehouseId, itemId (trace) |
| Lw26/allocation-panel/AllocationPanelPage.tsx | AllocationPanelPage | documentId in path |
| Lw26/bank-workbench/BankWorkbenchPages.tsx | UnmatchedLinesPage, DifferencePage, FlagsPage | bankAccountId shared, bankAccountId optional; matchId/journalLineId display |
| Lw26/print-library/PrintLibraryPage.tsx | PrintLibraryPage | none in scanned ID literals |
| Lw26/print-library/StandardTemplatesPage.tsx | StandardTemplatesPage | none in scanned ID literals |
| Lw26/recurring-runs/RecurringRunsPage.tsx | RecurringRunsPage | templateId in path, documentId display |
| Lw26/report-designs/ReportDesignsPage.tsx | ReportDesignsPage | baseDefinitionId display |
| Lw27/cheque-due-alerts/ChequeDueAlertsPage.tsx | ChequeDueAlertsPage | no filter; server scoped alerts |
## Implementation scope
Use existing Combobox for bounded lists, SearchPicker for server-paged lists; multi-select approved shared component or documented removable-list fallback. Reuse scoped lookup/label providers, no unbounded preload or unauthorized master-data lookups. Keep GUIDs as wire values only, display code/name where authorized; hidden or unresolved items use safe localized fallback. Document id in-path filters should consume a scoped chooser or existing selected-document context; do not fabricate endpoint. Preserve repeatable query parameter semantics, required filters, optional values and report pagination. Inspect all raw GUID cells and label permission rules. Fixed enums remain native select.
Cloud-only: shared report kit interfaces if boundary not reserved, lookup adapters/API contracts, authenticated transport, App.tsx/nav/command/launcher/view-id/error/message registrations, SP1–8 gaps. ChatGPT defines exact per-file reservation before launch, Local implements feature-scoped remediation only where permitted. Do not wire unsafe inputs before M2 is resolved; temporary test-only mounting is not production activation.
For every component and distinct tab state: AR/EN, keyboard, loading/empty/error/403/501/partial scope, filter persistence, picker no unauthorized labels/counts, request encoding tests, responsive and calculator states. Final visual QA requires actual screenshots at 1920x1080, 1366x768, 960x600 both locales and relevant tool states; compare approved R5/DS-00 and PAGE-PATTERNS, G1–G8. Cloud/owner performs Playwright/Tauri/native if console cannot. Existing components not operational until wired and reviewed. No per-screen redesign.
