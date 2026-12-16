# SLICES-A — LB-MASTER-03-FULL (ChatGPT preparation, 2026-12-16)

Status: proposed, not admitted. Reconciliation source RECON-A.md at 775356c5; B sources preserved from 7d0a3bdb. Exact proposed new paths in FILE-SCOPE.md / candidate manifest; absence, ownership and installed mechanism must be checked on final base. Do not write to reserved V4 P1/P2 or existing shared files. Every slice requires evidence bound to its head, actual tests (NOT RUN is not DONE), no invented permission, endpoint, design, accounting rule or data. No production activation, migrations, protected files, new tools or dependencies. Existing frontend work is read-only reference, not a permission to modify it.

## A-QA-01 / M3-QA-01 — assistance guide and Learning Mode (T-QA-005)
New: src/frontend/e2e-fullstack/specs/e2e-m3-assistance-learning.spec.ts.
Use e2e-019-preferences.spec.ts, existing support fixtures and actual assistance/Learning Mode implementation. Discover exact selectors and preference contract from code; do not assume there is a backend setting if it is only local. Assert existing approved behavior, toggle where supported, navigate and reopen, persistence across reload only at the documented scope, session/company isolation where server-backed, AR/EN and disabled features remain disabled. No mock interception in real-backend run; no real user data; restore fixture state in finally. If fixture or test registration is protected, submit a Cloud request, do not edit. Run using installed sanctioned E2E mechanism or mark NOT RUN and provide exact Cloud validation request.

## A-QA-02 / M3-QA-02 — SRS 21.9 cascading menus
New: src/frontend/e2e-fullstack/specs/e2e-m3-cascading-menu.spec.ts.
Use actual shell and formsMenu.test.tsx as behavior evidence. Test navigation, expansion/collapse, active route and keyboard, Arabic RTL and English LTR, permitted and denied menu entries, route deep link, no horizontal overflow at approved sizes; assert persistence only per existing contract, not fabricated across sessions. No shell/style edits. Real browser and real backend through sanctioned wrapper; if unavailable Cloud runs exact head.

## A-QA-03 / M3-QA-03 — SRS 21.10 restore physical-name invariant
New: tests/integration/Hasm.Database.IntegrationTests/Master3/Master3RestorePhysicalNamingPgTests.cs.
First compare PhysicalNamingAcceptanceTests, OldSchemaRestoreDrillTests, PhysicalEventSchemaTests and CompanyRestoreIsolationTests. Add only a demonstrably missing restore-path invariant using existing fixture and disposable database; verify physical schema/table names, company scoping, failure rollback/no unintended writes as supported by existing contract; no real backup restore, no new migration, no paid restore claims. If no missing invariant, remove this slice with evidence. Count source facts; use only approved local-pg-test.sh strict class gate, zero skipped; no admin-only result claimed as runtime-role evidence.

## A-DOC-01 / M3-DOC-01 — user guide for delivered operations (T-QA-007)
New: docs/user-guide/M3-OPERATIONS-EN.md and M3-OPERATIONS-AR.md. Explain only existing mapped, permission-authorized workflows verified on base: reports/read exports, operations and notifications as actually available. Cite routes, screens and refusal states; differentiate inert/blocked, role restrictions, disabled flags and demo/test data. Arabic RTL content and consistent glossary; no production readiness or unsupported accounting claims. Cross-reference existing DRAFT-V3-OPERATIONS guides instead of duplicating text; if already covered, write only verified gaps. Cloud terminology/visual review outstanding.

## A-DOC-02 / M3-DOC-02 — administrator guide for backup/restore and alerts
New: docs/admin-guide/M3-BACKUP-OPERATIONS-EN.md and M3-BACKUP-OPERATIONS-AR.md. Use actual CLI commands, existing runbooks, restore permissions and tested flows; separate trial from paid, local evidence from real target validation. Do not include production secrets, recommend bypasses or claim paid restore or update/activation is supported. Include failure/refusal, recovery and verification evidence; no invented retention policy. Draft until Cloud review.

## A-LNX-01 / M3-LNX-01 — Linux upgrade/rollback draft (alternate, UPD-002 gated)
New: docs/runbooks/linux/M3-UPGRADE-ROLLBACK-DRAFT.md. Read INSTALL.md and actual update contract. Document staging-only verification, package identity, backup preconditions, operator checks, explicit stop points before apply and rollback. No service changes, install commands executed, new privileged scripts or live target actions. Mark apply/rollback NOT VERIFIED and blocked on UPD-002; no synthetic success.

## A-LNX-02 / M3-LNX-02 — Linux deployment static hardening gap (alternate)
New: tests/unit/Hasm.Infrastructure.Tests/Master3/Master3LinuxDeploymentBoundaryTests.cs. Compare existing Lw20/LinuxDeploymentFilesTests.cs and scripts/linux/tests/test-linux-package.sh first. Add only uncovered, source-supported safety invariants for existing units/templates (service user, secret file permissions, TLS validation, package path/manifest validation as relevant); safe negative fixture in test memory/temp only. No existing deployment scripts or units edited. If no real gap, drop slice; not real Linux validation.

## A-LNX-03 / M3-LNX-03 — health smoke contract (alternate)
New: docs/runbooks/linux/M3-HEALTH-ACCEPTANCE.md. Compare V3-health-smoke.sh and existing readiness endpoint contract; document exact existing probes, failure interpretation, expected service state, safe operator steps, gaps requiring Cloud. No new health route or claim of real-server validation; T-LNX-003 Cloud and T-LNX-006 owner remain.

## Frontend admission conditions (A-UI-01..04)
All four require explicit per-screen design clearance under owner directive 2026-12-15. DS-02/03/09 are derived, G1 OPEN in some flows; fallback is allowed only if documented AND approved for this screen by Cloud/Codex. New isolated files only; no App.tsx, shared registry, shared components/tokens, layout or existing page changes. New page modules are not claimed reachable. Unwired API flows can be component-tested against approved contracts if permitted; never claim operational or real E2E. Registration, host placement, missing API contract, shared message imports and shared components are Cloud requests. No guessed contract, invented server calculation, client authorization substitute, tracking selection or financial rounding. Do not run V4 concurrently in overlapping scope.

## A-UI-01 / M3-UI-01 — purchasing
Proposed new exact paths: src/frontend/apps/web/src/pages/Master3/Purchasing.tsx, Purchasing.test.tsx, and src/frontend/packages/api-client/src/lw/master3-purchasing.ts, master3-purchasing.test.ts.
Read DS-02-PURCHASING, purchase-documents.md, purchase-accounting.md and existing CommercialDocuments.tsx. Implement approved isolated components for supported header/matching/GRNI/return/landed-cost flows only; no new tab placement or host registration without approved row. Server-calculated values read-only, no client arithmetic; preserve input on refusals/concurrency, permissions and gated state. Test AR/EN, disabled/unavailable routes, stale revisions, input preservation, no false success; typecheck/build and Cloud fidelity gate. Matching/GRNI G1 and route mapping are explicit dependencies.

## A-UI-02 / M3-UI-02 — sales
Proposed new exact paths: src/frontend/apps/web/src/pages/Master3/Sales.tsx, Sales.test.tsx, and src/frontend/packages/api-client/src/lw/master3-sales.ts, master3-sales.test.ts.
Read DS-03-SALES-AND-TRACKED-LINES, sales-documents.md, existing commercial and stock editors. Only approved isolated header/line components; server decides quantity, tracking availability and expiry, no auto-selection or new policy. Test 404/409 gated types, 412, permission refusal, tracked mismatch, input preservation, AR/EN and keyboard; host integration Cloud. Tracked disclosure G1 and unmapped routes block full operational delivery.

## A-UI-03 / M3-UI-03 — report designer editor
Proposed new exact paths: src/frontend/apps/web/src/pages/Master3/ReportDesignerEditor.tsx, ReportDesignerEditor.test.tsx, and src/frontend/packages/api-client/src/lw/master3-report-designer.ts, master3-report-designer.test.ts.
Read DS-09-REPORT-DESIGNER, report-designer.md, existing Lw26 library. Do not duplicate library or edit reserved paths. Approved workbench only; no formula execution in browser, server errors/version conflicts, private design 404, keyboard reorder, chart fallback only with clearance. G1 OPEN and missing shared components require Cloud design confirmation. 501/unmapped remains gated. AR/EN, typecheck/build, component tests and Cloud fidelity.

## A-UI-04 / M3-UI-04 — print template designer and shared preview
Proposed new exact paths: src/frontend/apps/web/src/pages/Master3/PrintTemplateEditor.tsx, PrintTemplateEditor.test.tsx, and src/frontend/packages/api-client/src/lw/master3-print-designer.ts, master3-print-designer.test.ts.
Actual DS-10 filename/reference and approved design not yet verified (guessed DS-10-PRINT-TEMPLATE-DESIGNER.md returned 404). Hold until lead supplies exact approved spec and preview contract, including B-3 interface if accepted. Read existing Lw26 print library, print-templates.md; no duplicate library, no client-side renderer or untrusted HTML, no fake preview. Only approved isolated editor/preview, authorized transport, server validation, revision errors, non-sealing preview, AR/EN and keyboard. Shared preview integration remains Cloud-owned until explicitly reserved.

## Common closure
Use new docs/evidence/lb-master-03-full/** for plan/state/needs/metrics/results; no overwriting MASTER-02 evidence. New paths are proposals, not grants; if existing path is present or another branch claims it, hold and request lead reconciliation. A slice with real code but no executable evidence is PARTIAL. E2E/browser and real Linux not inferred from unit/static results. Do not create empty artifacts or duplicate tests to satisfy counts.