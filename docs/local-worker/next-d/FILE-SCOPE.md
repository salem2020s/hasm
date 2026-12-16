# Exact candidate file scope (NOT A RESERVATION)

All are proposed new regular text files. Check each path absent in final base, protected-path policy, and current reservations/active branch diffs. No edits to existing product files; evidence is confined to new docs/evidence/lb-master-03-full/**. The active machine allow-list remains empty until final pin. Blocked candidates must not be added to launch scope unless separately cleared. No glob for product code.

| Slice | State | Candidate path |
|---|---|---|
| B-1 | READY-CONDITIONAL | `src/backend/Hasm.Infrastructure/Reporting/ReceivablesReportDefinitions.cs` |
| B-1 | READY-CONDITIONAL | `src/backend/Hasm.Infrastructure/Reporting/StockReportDefinitions.cs` |
| B-1 | READY-CONDITIONAL | `src/backend/Hasm.Infrastructure/Reporting/ChequeAndAggregationReportDefinitions.cs` |
| B-1 | READY-CONDITIONAL | `tests/unit/Hasm.Infrastructure.Tests/ReportData/ExtraReportDefinitionsTests.cs` |
| B-2 | READY-CONDITIONAL | `src/backend/Hasm.Infrastructure/Reporting/ReportDiscoveryService.cs` |
| B-2 | READY-CONDITIONAL | `tests/unit/Hasm.Infrastructure.Tests/ReportData/ReportDiscoveryServiceTests.cs` |
| B-2 | READY-CONDITIONAL | `tests/integration/Hasm.Database.IntegrationTests/Reporting/ReportDiscoveryPgTests.cs` |
| B-3 | READY-CONDITIONAL | `src/backend/Hasm.Infrastructure/PrintTemplates/Preview/PrintSampleData.cs` |
| B-3 | READY-CONDITIONAL | `src/backend/Hasm.Infrastructure/PrintTemplates/Preview/PrintPreviewService.cs` |
| B-3 | READY-CONDITIONAL | `tests/unit/Hasm.Infrastructure.Tests/PrintPreviewServiceTests.cs` |
| B-4 | READY-CONDITIONAL | `src/backend/Hasm.Infrastructure/PrintTemplates/CommercialSources/ChequePrintSource.cs` |
| B-4 | READY-CONDITIONAL | `tests/unit/Hasm.Infrastructure.Tests/ChequePrintSourceTests.cs` |
| B-4 | READY-CONDITIONAL | `tests/integration/Hasm.Database.IntegrationTests/ChequePrintSourcePgTests.cs` |
| B-5 | BLOCKED | `src/backend/Hasm.Infrastructure/Inbox/RecurringFailureAlertSource.cs` |
| B-5 | BLOCKED | `tests/unit/Hasm.Infrastructure.Tests/RecurringFailureAlertSourceTests.cs` |
| B-5 | BLOCKED | `tests/integration/Hasm.Database.IntegrationTests/NotificationCenterRecurringFailureTests.cs` |
| B-6 | READY-CONDITIONAL | `src/backend/Hasm.Infrastructure/Alerts/OperationalAlertEvaluator.cs` |
| B-6 | READY-CONDITIONAL | `tests/unit/Hasm.Infrastructure.Tests/OperationalAlertEvaluatorTests.cs` |
| B-7 | ALTERNATE | `docs/api-reference/M3-ROUTE-DRIFT.md` |
| M3-QA-01 | READY-CONDITIONAL | `src/frontend/e2e-fullstack/specs/e2e-m3-assistance-learning.spec.ts` |
| M3-QA-02 | READY-CONDITIONAL | `src/frontend/e2e-fullstack/specs/e2e-m3-cascading-menu.spec.ts` |
| M3-QA-03 | READY-CONDITIONAL | `tests/integration/Hasm.Database.IntegrationTests/Master3/Master3RestorePhysicalNamingPgTests.cs` |
| M3-DOC-01 | ALTERNATE | `docs/user-guide/M3-OPERATIONS-EN.md` |
| M3-DOC-01 | ALTERNATE | `docs/user-guide/M3-OPERATIONS-AR.md` |
| M3-DOC-02 | ALTERNATE | `docs/admin-guide/M3-BACKUP-OPERATIONS-EN.md` |
| M3-DOC-02 | ALTERNATE | `docs/admin-guide/M3-BACKUP-OPERATIONS-AR.md` |
| M3-LNX-01 | ALTERNATE | `docs/runbooks/linux/M3-UPGRADE-ROLLBACK-DRAFT.md` |
| M3-LNX-02 | ALTERNATE | `tests/unit/Hasm.Infrastructure.Tests/Master3/Master3LinuxDeploymentBoundaryTests.cs` |
| M3-LNX-03 | ALTERNATE | `docs/runbooks/linux/M3-HEALTH-ACCEPTANCE.md` |
| M3-UI-01 | BLOCKED | `src/frontend/apps/web/src/pages/Master3/Purchasing.tsx` |
| M3-UI-01 | BLOCKED | `src/frontend/apps/web/src/pages/Master3/Purchasing.test.tsx` |
| M3-UI-01 | BLOCKED | `src/frontend/packages/api-client/src/lw/master3-purchasing.ts` |
| M3-UI-01 | BLOCKED | `src/frontend/packages/api-client/src/lw/master3-purchasing.test.ts` |
| M3-UI-02 | BLOCKED | `src/frontend/apps/web/src/pages/Master3/Sales.tsx` |
| M3-UI-02 | BLOCKED | `src/frontend/apps/web/src/pages/Master3/Sales.test.tsx` |
| M3-UI-02 | BLOCKED | `src/frontend/packages/api-client/src/lw/master3-sales.ts` |
| M3-UI-02 | BLOCKED | `src/frontend/packages/api-client/src/lw/master3-sales.test.ts` |
| M3-UI-03 | BLOCKED | `src/frontend/apps/web/src/pages/Master3/ReportDesignerEditor.tsx` |
| M3-UI-03 | BLOCKED | `src/frontend/apps/web/src/pages/Master3/ReportDesignerEditor.test.tsx` |
| M3-UI-03 | BLOCKED | `src/frontend/packages/api-client/src/lw/master3-report-designer.ts` |
| M3-UI-03 | BLOCKED | `src/frontend/packages/api-client/src/lw/master3-report-designer.test.ts` |
| M3-UI-04 | BLOCKED | `src/frontend/apps/web/src/pages/Master3/PrintTemplateEditor.tsx` |
| M3-UI-04 | BLOCKED | `src/frontend/apps/web/src/pages/Master3/PrintTemplateEditor.test.tsx` |
| M3-UI-04 | BLOCKED | `src/frontend/packages/api-client/src/lw/master3-print-designer.ts` |
| M3-UI-04 | BLOCKED | `src/frontend/packages/api-client/src/lw/master3-print-designer.test.ts` |

Count: 45 distinct proposed paths, plus separate evidence directory. Existing files referenced by SLICES-A/B are read-only. Excluded: Program.cs, Setup, migrations, dictionaries, permissions, catalogs, route registry, shared frontend, current V4 paths, current lb-next evidence, deployment scripts, shell/test runner policies. Any additional file is a Cloud request, not implicit authority.