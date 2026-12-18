# HASM Windows internal preview 17: runtime capability matrix

**UNSIGNED INTERNAL TEST PREVIEW. Not a release, not for production.** The source is the frozen commit `a890a1224212efed6473b8aa0dd9690e2730c99d` of `feature/batch-1-2-cloud`. Everything below was reconciled against that commit's runtime composition, not against design documents:
- the endpoint groups mapped by `src/backend/Hasm.Api/Program.cs`;
- the production registries in `CommercialSetup`;
- the enable gates;
- the frontend routes (`App.tsx` and `screenRegistry.tsx`);
- the permission-to-preset mapping, read by running a throwaway program against the compiled `PermissionCatalog`/`PresetRoles`, so it was executed rather than parsed.

The catalogue holds 245 permissions. **80 of them are held by NO preset role.** Nobody can obtain such a permission: a role can only be granted by someone who already holds every permission in it, and no administrative command grants it. A screen guarded by one of them stays invisible, and its endpoints answer 403. This preview does not widen any role, and it bypasses no gate.

Classes:
- **A**: fully operational and reachable through the UI.
- **B**: operational through the backend or `Hasm.Admin`, but with no UI.
- **C**: implemented, but awaiting wiring (an unregistered screen or an unmapped route).
- **D**: implemented, but awaiting an activation or authorization gate.
- **E**: incomplete or genuinely blocked.

"CA" means the Company Administrator preset, which the setup script grants to the first user. "Offline grant" means a `Hasm.Admin grant-*` command; for a PRIVILEGED preset it also needs the `approval-request`/`approval-approve` flow (Hasm.Admin usage text; `docs/WINDOWS-TEST-GUIDE.md` sections 3 and 10).

## A. Fully operational through the UI

| Area | Screens (route) | Who can use it | Notes |
|---|---|---|---|
| Sign-in and own account | login with password and TOTP, company selection, `/account/security`, `/account/notes`, preferences, notification centre | any signed-in user | MFA policy `/company/mfa-policy` (CA) |
| Company setup | `/company/details`, `/company/currencies`, `/company/branches`, `/company/warehouses`, `/company/numbering`, `/company/history`, `/company/numbering-register` | CA | the numbering-register export needs `company.numbering.export` (no preset, class D) |
| Fiscal years and periods | `/company/fiscal-years` (create, close and reopen periods, final close), `/company/fiscal-closing` | CA; approving an exceptional reopen needs a second user with Fiscal Approver (offline grant, privileged) | segregation of duties |
| Chart of accounts and cost centres | `/company/accounts` (with business-type templates), `/company/cost-centers`, `/company/cost-center-policies`, `/company/approval-policies`, `/company/flow-mode` (view only if held: flow mode is class D) | CA | |
| Journals | `/accounting/journal`: create, edit draft, submit, post, reverse; foreign-currency lines with rate override | CA creates and posts; approval under an approval policy needs a second user with Journal Approver (offline grant, privileged) | **Open defect QA-2026-12-05/F-120 (NOT fixed):** `JournalService.UpdateDraftAsync` has no automatic-source guard, so a draft with an automatic source may be editable through the API. Record whatever you observe. |
| Ledger and statements | `/accounting/reports` (general ledger, trial balance, account statements), `/accounting/report-center`, `/accounting/operational-reports`, `/accounting/statements` (financial statements), `/accounting/statement-mapping`, `/accounting/aggregation` (multi-company trial balance) | CA | XLSX/PDF export of ledger reports and statements (CA). The aggregation export answers 501 `aggregation_export_not_enabled` (class D). |
| Exchange rates | `/company/exchange-rates` (enter rates), foreign-currency journals | CA | Closing-rate approval, FX revaluation and FX classification are class D |
| Inventory master data | `/inventory/items` (barcodes), `/inventory/groups`, `/inventory/units`, inventory settings, `/inventory/accounting` (inventory accounting mapping) | CA | |
| Stock | `/inventory/stock-documents` (create, submit, approve, post, reverse), `/inventory/negative-stock` (exceptions), `/inventory/stock-balances` (balances and item ledger), `/inventory/stocktakes` | CA | Posting uses the costing engine: FIFO or moving (weighted) average per valuation setting; the ledger effect comes from the inventory accounting mapping |
| Parties | `/company/parties` (customer and supplier registry), `/admin/party-proposals` (central approval), `/company/party-roles` (incl. sales representatives) | CA; the central administrator for proposals | The party registry is master data only: there are no receivables or payables screens (class D) |
| Tax and pricing setup | `/company/taxes`, `/company/pricing` | CA | |
| Imports | `/company/imports`: chart of accounts, parties, inventory master data (XLSX/CSV upload, mapping, dry run, submit, apply) | CA submits; approval needs a second user with Import Approver (offline grant, privileged) | |
| Attachments | attachment upload and view on documents, `/company/attachment-retention` | CA; approving a retention action needs Retention Approver (preset exists, but there is no `Hasm.Admin` grant command, so it is class D for approval) | |
| Cash and bank accounts | `/company/cash-accounts`, `/accounting/cash-movement` | Cash Account Manager (offline grant, privileged); the full account number needs Cash Account Sensitive Viewer | Not in CA by owner decision (X4-PRESET-ROLE) |
| Commercial documents screen | `/commercial/documents` | CA (visible) | Opens, but offers no document type that can be created: the only production type, `purchase_order`, needs purchasing permissions that no preset holds (class D) |
| Low-stock widget, inbox | min-stock thresholds and the low-stock widget on the home page; document inbox (`/api/v1/company/inbox`, `/api/v1/me/inbox`) | CA for the low-stock widget; every user for their own inbox | |
| Commercial reports | `/commercial/daily-transactions`, `/commercial/document-movement`, `/commercial/document-flow` | CA | Reachable but empty: production has no usable commercial document type (see D) |
| Interface | Arabic RTL and English LTR on every screen; the same frontend on Web and Desktop | | |

## B. Operational through the backend or `Hasm.Admin`, but with no UI

| Capability | How | Notes |
|---|---|---|
| Users, memberships, roles, role assignments | REST `/api/v1/admin/users`, `/api/v1/access/...` (guide section 10) | There is no administration screen for users or roles |
| Second identity administrator, privileged grants | `Hasm.Admin bootstrap-second-admin`, `approval-request`, `approval-approve`, `grant-*` | Offline only |
| Backup and restore | `Hasm.Admin backup-company`, `backup-run`, `trial-restore-company`, `backup-recovery-test`, `backup-keys`, signing keys | CLI only. Automatic retention deletion is inactive (D-137) |
| Audit integrity | `Hasm.Admin audit-verify`, `audit-export`, `audit-export-verify`, `audit-readiness`, `audit-anchor` | read-only |
| Company provisioning and migrations | `register-company`, `provision-company`, `migrate-companies`, `postgres-preflight` | used by the setup script |
| Lot, serial and expiry tracking activation | `Hasm.Admin tracking-precheck`, `acknowledge-tracking-quantity-only`, `activate-tracking` | Activation only. Tracking screens and reports are class D |
| Migration templates, inter-branch clearing | `/api/v1/company/data-migration` template endpoints (mapped); inter-branch clearing endpoints (mapped; the screen is not registered, class C) | The migration actions themselves are class D |
| Offline drafts (desktop) | `/api/v1/company/drafts` eligible types and validation (dry run) | No eligible production type while commercial types are inert |

## C. Implemented, awaiting wiring

| Item | State |
|---|---|
| Report designs screen (`ReportDesignsPage`), inter-branch clearing screen (`InterBranchClearingPage`), bank workbench matching pages | Built, but not in the route or screen registry |
| Data migration analysis route (`MapMigrationAnalysisEndpoints`) | Not mapped. It waits for the exact-hash authorization of system migration 0049 (WIRING-REQUEST W-1), and the runner gate is OFF |
| Reservations route (`MapReservationEndpoints`) | Not mapped. There is no store, table or migration |
| Q-L42 (99672f5b), Q-L43 (732dd4e8) | Not integrated: frozen under D-679. Q-L43 has REQUEST CHANGES (M1: the seam is blind to company and user) |
| Q-L37 | Checkpoint only (`local/q-l37-c2-wp6` 17b640ea), frozen |
| `/dev/preview/*` | Development galleries only, not business features |

## D. Implemented, awaiting an activation or authorization gate

Every gate below is intentionally closed. Opening any of them needs an owner-authorized change, usually to protected files (PermissionCatalog/presets plus an exact-hash migration under D-214). **None is opened in this preview.**

| Capability | Exact blocker |
|---|---|
| Sales and purchasing: quotations, orders, goods receipts, supplier invoices, sales invoices, returns | Production registers only the `purchase_order` type (D-287), which has no stock or ledger effect. The side-table route groups `MapPurchaseDocumentEndpoints`, `MapPurchaseAccountingEndpoints` and `MapSalesDocumentEndpoints` are NOT mapped in `Program.cs` (only the test composition maps them). Every other type exists only in the test composition. There are no physical effects before D-274 (7) and no accounting effects before S4d-8. `company.purchasing.*`, `company.sales.*`, `company.purchasemappings.*`, `company.commercialaccounting.*` and `company.commercialdocs.flow`: no preset |
| Receivables, payables, statements, ageing, allocations | `company.receivables.view` and `company.allocations.*`: no preset. The allocation write gate is closed (501 `allocation_writes_not_enabled`, FIN-02) |
| Cash vouchers and cash transfers (creating, submitting, posting) | create, update, submit and cancel: no preset. The Cash Approver preset holds view, approve and reverse, but `Hasm.Admin` has no grant command for it (like Retention Approver). The posting gate `CashPostingGate` opens only when both the accounting review and the security review are recorded |
| Cheques | `company.cheques.*`: no preset. `ClosedChequeWriteGate` (always closed in production) |
| Bank statement import and bank reconciliation, reconciliation reopen, commercial reconciliation | `company.reconciliation.*`: no preset. The reopen gate is OFF (`reopen_not_enabled`) |
| Recurring runs | `company.recurring.*`: no preset. The scheduler is OFF (`Recurring:Scheduler:Enabled`) |
| Print template library, standard templates, printing through templates | `company.printtemplates.*`: no preset |
| Report designer | `company.reportdesigner.*`: no preset. No store is registered (501 `report_designer_not_enabled`) |
| Lot, serial and expiry tracking reports, expiry corrections, tracking reassignments | `company.stocktracking.*`, `company.stockexpiry.correct`, `company.stockreassignment.*`: no preset |
| Stock valuation report, document-report and numbering exports | `company.stockbalance.export`, `company.documentreports.export`, `company.numbering.export`: no preset |
| FX revaluation, closing-rate approval, FX classification | `company.fxrevaluation.*`, `company.exchangerates.closing.approve`, `company.fxclassification.configure`: no preset |
| Flow mode policy | `company.flowmode.*`: no preset |
| Data migration (prepare, approve, apply, accept, profiles) | `company.migration.*`: no preset. Analysis is unmapped (C). The Trial counter port has no production implementation (D-569) |
| Back-dated posting override, attachment quota, compensation plans | no preset |
| Licensing and Trial limits | D-569. The signing-key allow-list stays a licensing activation blocker |
| Aggregation export | 501 `aggregation_export_not_enabled` |

Sanctioned test compositions (the test registry replacing the production one, in automated suites on disposable PostgreSQL 5433 clusters) exercise many class-D flows. Those suites are evidence of the code only: they are **not** part of this package and cannot be enabled in it.

## E. Incomplete or genuinely blocked

| Item | Blocker |
|---|---|
| Real-backend end-to-end UI suite (N-1) | Not run: every MASTER-04 phase is BLOCKED-PARTIAL on N-1 |
| `claude/vite-lockfile-bump` (vite 8.3.6 to 8.3.8, GHSA-p4f5-76q4-ffq7) | Not integrated: the offline npm cache has no 8.3.8, so it needs an owner prefetch. **This preview ships vite 8.3.6.** It is a build tool only and is not in the runtime bundle |
| Native Windows acceptance | NOT VERIFIED until you run section 7 of the acceptance guide |
| Code signing, auto-update, Windows service host, first-run wizard | Not delivered (Phase 4.x) |
