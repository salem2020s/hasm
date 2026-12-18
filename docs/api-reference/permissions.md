# Permission catalog reference

Source of truth: `PermissionCatalog.Default` in `src/backend/Hasm.Infrastructure/Access/PermissionCatalog.cs` (resources at lines 79-227). A permission code is `<resource>.<action>`; for example `access.roles.update`. The catalog is code: roles reference permissions by code, unknown codes are rejected and never grant anything (`:42-46`).

This file is machine-checked by `PermissionCatalogReferenceConformanceTests` (tests/unit/Hasm.Infrastructure.Tests/Lw15): the set of resources, each resource's scope and each resource's actions must equal the catalog. A resource added or changed in the catalog without a change here fails that test.

Scope column: `company` = company-wide only; `branch` = may be exercised through a branch-scoped assignment (only for that branch); `warehouse` = may be exercised through a warehouse-scoped assignment (only for that warehouse, no inheritance from branch scope). A resource marked "+cc" also accepts cost-centre-scoped grants (`AcceptsCostCenter`). The scope is the NARROWEST scope the resource's data lives at (`:31`).

Notes are quoted or paraphrased from the catalog comments only. "No preset" means the comment says the resource is in NO preset role. Presets and the privileged-access list are defined elsewhere in the same file (`PresetRoles`, `PrivilegedAccess`) and are NOT RE-VERIFIED here; use the catalog itself to decide who holds a code.

| Resource | Scope | Actions | Notes |
|---|---|---|---|
| `access.members` | company | view, create, delete | access administration (`:81`) |
| `access.roles` | company | view, create, update, delete | `:82` |
| `access.assignments` | company | view, create, delete | `:83` |
| `access.audit` | company | view | `:84` |
| `access.mfapolicy` | company | view, update | company MFA policy; only the Company Administrator preset holds it (`:85-86`) |
| `company.profile` | company | view, update | `:88` |
| `company.settings` | company | view, update | `:89` |
| `company.currencies` | company | view, update | `:90` |
| `company.config` | company | view | `:91` |
| `company.branches` | branch | view, update | viewing and editing are exercisable through a branch-scoped assignment (`:92-94`) |
| `company.branchstructure` | company | create, activate, designate | change the company structure; company-wide only (`:95`) |
| `company.warehouses` | warehouse | view, update | `:98` |
| `company.warehousestructure` | company | create, activate | `:99` |
| `company.fiscalyears` | company | view, create, close | `:101` |
| `company.fiscalperiods` | company | close, finalclose, reopen | soft closing, reopening a soft close and final closing are separate permissions (`:100`, `:102`) |
| `company.fiscalreopen` | company | view, create, approve | approval workflow for exceptional reopening: create = request, approve = approve and execute; approve is in no preset except Fiscal Approver; self-approval is refused by the service and by PostgreSQL (`:103-105`) |
| `company.accounts` | company | view, create, update, activate, recode, restructure, configure | `:108` |
| `company.numbering` | company | view, configure, export | export (D-638) is the gate of the numbering register export, in no preset |
| `company.exchangerates` | company | view, create | entering a rate is the only write, append-only history (`:111-112`) |
| `company.costcenters` | company | view, create, update, activate, recode, restructure | `:114` |
| `company.approvalpolicies` | company | view, create, update, activate | configuration only (`:115-116`) |
| `company.journal` | branch +cc | view, create, update, submit, approve, post, reverse | approve is NOT in the Company Administrator preset (`:117-119`) |
| `company.journalsoftclosed` | company | post | `:120` |
| `company.journalrate` | company | override | `:121` |
| `company.ledgersettings` | company | view, configure | `:122` |
| `company.ledgerreports` | branch +cc | view, export | `:123-124` |
| `company.costcenterpolicies` | company | view, configure | `:126` |
| `company.fiscalclosing` | company | view, configure, create, reverse | `:128` |
| `company.imports` | company | view, upload, configure, submit, approve, apply, cancel | each import adapter additionally requires its own business permission (`:129-130`) |
| `company.financialstatements` | branch +cc | view, export | `:132` |
| `company.statementmapping` | company | view, configure | `:134` |
| `company.units` | company | view, create, update, activate | `:136` |
| `company.itemgroups` | company | view, create, update, activate | `:137` |
| `company.items` | company | view, create, update, activate | `:138` |
| `company.barcodes` | company | create, activate | `:139` |
| `company.inventorysettings` | company | view, configure | `:140` |
| `company.inventoryaccounting` | company | view, configure | `:144` |
| `company.stockdocs` | warehouse | view, create, update, submit, approve, cancel, post, reverse, negativeexception | a transfer needs the permission on BOTH warehouses; the approver is never the submitter (`:141-146`) |
| `company.stockbalance` | warehouse | view, export | export is in no preset; the export endpoint requires BOTH view and export per warehouse (`:147-149`) |
| `company.stockexpiry` | company | correct | privileged; no preset holds it (`:150-152`) |
| `company.stocktracking` | company | view, configure, export | privileged; no preset holds any of the codes; export (D-638) gates the tracking report exports |
| `company.stockreassignment` | company | view, create, submit, approve | privileged; no preset holds any of the four (`:156-158`) |
| `company.compensationplans` | warehouse | create, approve, execute | privileged; no preset holds a code (`:159-161`) |
| `company.stocktake` | warehouse | view, create, update, submit, approve, cancel | `:162-163` |
| `company.parties` | company | view, create, update, submit, configure | no company permission approves a shared-data proposal (`:164-167`) |
| `company.tax` | company | view, configure | `:168-169` |
| `company.partyroles` | company | view, configure | `:170` |
| `company.salesreps` | company | view, configure | `:171` |
| `company.pricing` | company | view, configure, override | `:172` |
| `company.commercialdocs` | branch | view, create, update, submit, approve, cancel, close, flow | approve is not in the Company Administrator preset; close = the short-close action; flow (D-642) = the document-flow view, in no preset |
| `company.attachments` | company | view, upload, delete | `:175` |
| `company.attachmentssensitive` | company | view, upload | `:176` |
| `company.attachmentquota` | company | configure | granted to no preset role (`:177`) |
| `company.attachmentretention` | company | view, configure, hold, approve, execute | approve is not in the Company Administrator preset (`:178-180`) |
| `company.cashaccounts` | branch | view, create, update, activate | update and activate are privileged (`:181-183`) |
| `company.cashaccountssensitive` | branch | view | the full bank account number (`:184`) |
| `company.cashvouchers` | branch | view, create, update, submit, approve, cancel, reverse | approve and reverse are inert behind the posting gate and in no preset (`:185-188`) |
| `company.cashtransfers` | branch | view, create, update, submit, approve, cancel, reverse | approve and reverse are inert behind the posting gate and in no preset (`:189-191`) |
| `company.purchasing` | branch | view, update | in no preset (`:192-195`) |
| `company.purchasing.pricing` | branch | update | privileged resource (`:196`) |
| `company.sales` | branch | view, update | update is privileged; in no preset (`:197-199`) |
| `company.purchasemappings` | company | view, configure, approve | catalog only at the time of the comment; no preset (`:200-202`) |
| `company.cheques` | branch | view, register, transition | no preset; register is ordinary, transition is PRIVILEGED (D-642, Q-CASH-007 open: settling or returning has a money effect); no route enforces register or transition yet |
| `company.receivables` | branch | view | no preset (`:206-208`) |
| `company.flowmode` | company | view, configure, approve | privileged; no preset (`:209-212`) |
| `company.reconciliation` | company | view, import, match, review, acknowledge, export | privileged company resource; no preset; export (D-638) gates the reconciliation report export; no close, reject or reopen code exists (design open) |
| `company.recurring` | company | view, retry, create, update, skip | company-scoped; no preset; create, update (edit, pause, resume) and skip (one cycle) are D-642 template-administration codes, privileged, not enforced yet |
| `company.documentreports` | branch | export | D-637/D-638: complete csv/xlsx/pdf export of the document movement and daily transaction reports; in no preset |
| `company.allocations` | branch | view, allocate | D-637/D-638, catalogue only, no preset; only view has a (read) route |
| `company.allocations.unallocate` | branch | request, approve | D-637/D-638; request ordinary, approve privileged (by action); the approver is never the requester |
| `company.migration` | company | analyze, prepare, approve, apply, accept | D-639/D-642, privileged resource (Q-MIG-002), no preset; duties of the migration matrix (D-578) |
| `company.migration.profile` | company | request, approve | D-642, privileged; the requester differs from the approver |
| `company.reservations` | warehouse | view, create, release | D-639, ordinary, no preset; deliberately no override code (Q-R7) |
| `company.exchangerates.closing` | company | approve | D-639, privileged by action: independent confirmation of a closing rate (entering stays `company.exchangerates.create`) |
| `company.backdatedposting` | company | override | D-639, privileged; never bypasses a closed period |
| `company.fxrevaluation` | company | request, approve | D-642; approve is privileged |
| `company.fxclassification` | company | configure | D-642, privileged |
| `company.reportdesigner` | company | design, run, share | D-642, privileged resource; run also needs the base report's permission |
| `company.printtemplates` | company | design, publish, retire, print | no preset; publish and retire are privileged (`:219-221`) |
| `company.commercialaccounting` | company | view, configure, approve, recreate | privileged; no preset; `recreate` is the manual re-creation of a cancelled cost-of-goods-sold reclassification journal (`:222-226`) |

## Per-code table

One row per permission code of the catalog. Columns:
- Privileged: `yes` when `PrivilegedAccess.IsPrivilegedPermission` is true (resource listed as privileged, individually listed, resource not listed as ordinary, or one of the actions approve, override, reopen, finalclose, negativeexception).
- Presets: the preset role keys of `PresetRoles.Definitions` that contain the code; `none` when no preset contains it. The Company Administrator preset is every catalog code except the exclusion list in `PresetRoles`.
- Documented routes: the route-table files of this reference whose rows name the code, with the number of rows, as `folder/file.md (n)`; `none documented` when no row names it. A route that enforces the code through a service that this reference did not read is not counted.
- The catalog has no per-code description text (only per-resource comments, quoted in the table above).

| Code | Privileged | Presets | Documented routes |
|---|---|---|---|
| `access.members.view` | yes | company-administrator, access-manager, access-auditor | company/access.md (1) |
| `access.members.create` | yes | company-administrator, access-manager | company/access.md (1) |
| `access.members.delete` | yes | company-administrator, access-manager | company/access.md (1) |
| `access.roles.view` | yes | company-administrator, access-manager, access-auditor | company/access.md (2) |
| `access.roles.create` | yes | company-administrator | company/access.md (1) |
| `access.roles.update` | yes | company-administrator | company/access.md (1) |
| `access.roles.delete` | yes | company-administrator | company/access.md (1) |
| `access.assignments.view` | yes | company-administrator, access-manager, access-auditor | company/access.md (1) |
| `access.assignments.create` | yes | company-administrator, access-manager | company/access.md (1) |
| `access.assignments.delete` | yes | company-administrator, access-manager | company/access.md (1) |
| `access.audit.view` | yes | company-administrator, access-auditor | company/access.md (1) |
| `access.mfapolicy.view` | yes | company-administrator | company/access.md (1) |
| `access.mfapolicy.update` | yes | company-administrator | company/access.md (1) |
| `company.profile.view` | no | company-administrator | company/company-configuration.md (1) |
| `company.profile.update` | no | company-administrator | company/company-configuration.md (2) |
| `company.settings.view` | yes | company-administrator | company/company-configuration.md (2) |
| `company.settings.update` | yes | company-administrator | company/company-configuration.md (1) |
| `company.currencies.view` | no | company-administrator | company/company-configuration.md (2) |
| `company.currencies.update` | no | company-administrator | company/company-configuration.md (1) |
| `company.config.view` | no | company-administrator, access-auditor | company/company-configuration.md (1) |
| `company.branches.view` | no | company-administrator | company/branches.md (2) |
| `company.branches.update` | no | company-administrator | company/branches.md (1) |
| `company.branchstructure.create` | no | company-administrator | company/branches.md (1) |
| `company.branchstructure.activate` | no | company-administrator | company/branches.md (2) |
| `company.branchstructure.designate` | no | company-administrator | company/branches.md (2) |
| `company.warehouses.view` | no | company-administrator | inventory/warehouses-and-min-stock.md (2) |
| `company.warehouses.update` | no | company-administrator | inventory/warehouses-and-min-stock.md (1) |
| `company.warehousestructure.create` | no | company-administrator | inventory/warehouses-and-min-stock.md (1) |
| `company.warehousestructure.activate` | no | company-administrator | inventory/warehouses-and-min-stock.md (2) |
| `company.fiscalyears.view` | no | company-administrator, fiscal-approver | ledger/fiscal.md (2) |
| `company.fiscalyears.create` | no | company-administrator | ledger/fiscal.md (1) |
| `company.fiscalyears.close` | no | company-administrator | ledger/fiscal.md (1) |
| `company.fiscalperiods.close` | no | company-administrator | ledger/fiscal.md (1) |
| `company.fiscalperiods.finalclose` | yes | company-administrator | ledger/fiscal.md (1) |
| `company.fiscalperiods.reopen` | yes | company-administrator | ledger/fiscal.md (1) |
| `company.fiscalreopen.view` | no | company-administrator, fiscal-approver | ledger/fiscal.md (1) |
| `company.fiscalreopen.create` | no | company-administrator | ledger/fiscal.md (3) |
| `company.fiscalreopen.approve` | yes | fiscal-approver | ledger/fiscal.md (2) |
| `company.accounts.view` | no | company-administrator | ledger/accounts.md (2) |
| `company.accounts.create` | no | company-administrator | ledger/accounts.md (2) |
| `company.accounts.update` | no | company-administrator | ledger/accounts.md (1) |
| `company.accounts.activate` | no | company-administrator | ledger/accounts.md (2) |
| `company.accounts.recode` | no | company-administrator | ledger/accounts.md (1) |
| `company.accounts.restructure` | no | company-administrator | ledger/accounts.md (1) |
| `company.accounts.configure` | no | company-administrator | ledger/accounts.md (1) |
| `company.numbering.view` | no | company-administrator | ledger/rates-and-numbering.md (1) |
| `company.numbering.configure` | no | company-administrator | ledger/rates-and-numbering.md (1) |
| `company.numbering.export` | no | report-designer | none documented |
| `company.exchangerates.view` | no | company-administrator | ledger/rates-and-numbering.md (3) |
| `company.exchangerates.create` | no | company-administrator | ledger/rates-and-numbering.md (1) |
| `company.costcenters.view` | no | company-administrator | company/cost-centers.md (2) |
| `company.costcenters.create` | no | company-administrator | company/cost-centers.md (1) |
| `company.costcenters.update` | no | company-administrator | company/cost-centers.md (1) |
| `company.costcenters.activate` | no | company-administrator | company/cost-centers.md (2) |
| `company.costcenters.recode` | no | company-administrator | company/cost-centers.md (1) |
| `company.costcenters.restructure` | no | company-administrator | company/cost-centers.md (1) |
| `company.approvalpolicies.view` | yes | company-administrator | company/approval-policies.md (2) |
| `company.approvalpolicies.create` | yes | company-administrator | company/approval-policies.md (1) |
| `company.approvalpolicies.update` | yes | company-administrator | company/approval-policies.md (1) |
| `company.approvalpolicies.activate` | yes | company-administrator | company/approval-policies.md (2) |
| `company.journal.view` | no | company-administrator, journal-approver | ledger/journal.md (3) |
| `company.journal.create` | no | company-administrator | ledger/fiscal.md (2), ledger/journal.md (2) |
| `company.journal.update` | no | company-administrator | ledger/journal.md (3) |
| `company.journal.submit` | no | company-administrator | ledger/journal.md (2) |
| `company.journal.approve` | yes | journal-approver | ledger/journal.md (1) |
| `company.journal.post` | no | company-administrator | ledger/journal.md (1) |
| `company.journal.reverse` | no | company-administrator | ledger/journal.md (1) |
| `company.journalsoftclosed.post` | yes | company-administrator | cash/cash-vouchers.md (1), ledger/journal.md (1) |
| `company.journalrate.override` | yes | company-administrator | none documented |
| `company.ledgersettings.view` | yes | company-administrator | ledger/journal.md (1) |
| `company.ledgersettings.configure` | yes | company-administrator | ledger/journal.md (1) |
| `company.ledgerreports.view` | no | company-administrator | ledger/reports.md (4) |
| `company.ledgerreports.export` | no | company-administrator | ledger/reports.md (3) |
| `company.costcenterpolicies.view` | yes | company-administrator | company/cost-center-policies.md (4) |
| `company.costcenterpolicies.configure` | yes | company-administrator | company/cost-center-policies.md (2) |
| `company.fiscalclosing.view` | no | company-administrator | ledger/fiscal.md (3) |
| `company.fiscalclosing.configure` | no | company-administrator | ledger/fiscal.md (1) |
| `company.fiscalclosing.create` | no | company-administrator | ledger/fiscal.md (2) |
| `company.fiscalclosing.reverse` | no | company-administrator | ledger/fiscal.md (2) |
| `company.imports.view` | no | company-administrator, import-approver | company/imports.md (12) |
| `company.imports.upload` | no | company-administrator | company/imports.md (9) |
| `company.imports.configure` | yes | company-administrator | company/imports.md (3) |
| `company.imports.submit` | no | company-administrator | company/imports.md (2) |
| `company.imports.approve` | yes | import-approver | company/imports.md (2) |
| `company.imports.apply` | no | company-administrator | company/imports.md (1) |
| `company.imports.cancel` | no | company-administrator | company/imports.md (1) |
| `company.financialstatements.view` | no | company-administrator | ledger/statements.md (1) |
| `company.financialstatements.export` | no | company-administrator | ledger/statements.md (1) |
| `company.statementmapping.view` | no | company-administrator | ledger/statements.md (3) |
| `company.statementmapping.configure` | no | company-administrator | ledger/statements.md (1) |
| `company.units.view` | no | company-administrator | inventory/master-data.md (1) |
| `company.units.create` | no | company-administrator | inventory/master-data.md (1) |
| `company.units.update` | no | company-administrator | inventory/master-data.md (1) |
| `company.units.activate` | no | company-administrator | inventory/master-data.md (2) |
| `company.itemgroups.view` | no | company-administrator | inventory/master-data.md (1) |
| `company.itemgroups.create` | no | company-administrator | inventory/master-data.md (1) |
| `company.itemgroups.update` | no | company-administrator | inventory/master-data.md (1) |
| `company.itemgroups.activate` | no | company-administrator | inventory/master-data.md (2) |
| `company.items.view` | no | company-administrator | inventory/master-data.md (7) |
| `company.items.create` | no | company-administrator | inventory/master-data.md (1) |
| `company.items.update` | no | company-administrator | inventory/master-data.md (1), inventory/warehouses-and-min-stock.md (2) |
| `company.items.activate` | no | company-administrator | inventory/master-data.md (2) |
| `company.barcodes.create` | no | company-administrator | inventory/master-data.md (1) |
| `company.barcodes.activate` | no | company-administrator | inventory/master-data.md (2) |
| `company.inventorysettings.view` | no | company-administrator | inventory/master-data.md (1), inventory/negative-stock.md (2) |
| `company.inventorysettings.configure` | no | company-administrator | inventory/master-data.md (1), inventory/negative-stock.md (4) |
| `company.inventoryaccounting.view` | no | company-administrator | inventory/inventory-accounting.md (2), inventory/negative-stock.md (1) |
| `company.inventoryaccounting.configure` | no | company-administrator | inventory/inventory-accounting.md (1), inventory/negative-stock.md (1) |
| `company.stockdocs.view` | no | company-administrator | inventory/negative-stock.md (3), inventory/stock-documents.md (2), inventory/stock-posting-and-adjustments.md (4) |
| `company.stockdocs.create` | no | company-administrator | inventory/stock-documents.md (1), inventory/stock-posting-and-adjustments.md (1), inventory/stocktakes.md (1) |
| `company.stockdocs.update` | no | company-administrator | inventory/stock-documents.md (2) |
| `company.stockdocs.submit` | no | company-administrator | inventory/stock-documents.md (1) |
| `company.stockdocs.approve` | yes | company-administrator | inventory/stock-documents.md (2) |
| `company.stockdocs.cancel` | no | company-administrator | inventory/stock-documents.md (1) |
| `company.stockdocs.post` | no | company-administrator | inventory/stock-posting-and-adjustments.md (2) |
| `company.stockdocs.reverse` | no | company-administrator | inventory/stock-posting-and-adjustments.md (2) |
| `company.stockdocs.negativeexception` | yes | company-administrator | inventory/negative-stock.md (1) |
| `company.stockbalance.view` | no | company-administrator | inventory/stock-balances.md (6), inventory/warehouses-and-min-stock.md (4) |
| `company.stockbalance.export` | no | storekeeper | inventory/stock-balances.md (1) |
| `company.stockexpiry.correct` | yes | inventory-controller | none documented |
| `company.stocktracking.view` | yes | inventory-controller | inventory/stock-tracking.md (5) |
| `company.stocktracking.configure` | yes | inventory-controller | inventory/stock-tracking.md (1) |
| `company.stocktracking.export` | yes | inventory-controller | none documented |
| `company.stockreassignment.view` | yes | inventory-controller, stock-reassignment-approver | none documented |
| `company.stockreassignment.create` | yes | inventory-controller | none documented |
| `company.stockreassignment.submit` | yes | inventory-controller | none documented |
| `company.stockreassignment.approve` | yes | stock-reassignment-approver | none documented |
| `company.compensationplans.create` | yes | compensation-planner | none documented |
| `company.compensationplans.approve` | yes | compensation-approver | none documented |
| `company.compensationplans.execute` | yes | compensation-planner | none documented |
| `company.stocktake.view` | no | company-administrator | inventory/stock-posting-and-adjustments.md (2), inventory/stocktakes.md (3) |
| `company.stocktake.create` | no | company-administrator | inventory/stocktakes.md (1) |
| `company.stocktake.update` | no | company-administrator | inventory/stocktakes.md (3) |
| `company.stocktake.submit` | no | company-administrator | inventory/stocktakes.md (1) |
| `company.stocktake.approve` | yes | company-administrator | inventory/stocktakes.md (2) |
| `company.stocktake.cancel` | no | company-administrator | inventory/stocktakes.md (1) |
| `company.parties.view` | no | company-administrator | parties/parties.md (2) |
| `company.parties.create` | no | company-administrator | parties/parties.md (1) |
| `company.parties.update` | no | company-administrator | parties/parties.md (1) |
| `company.parties.submit` | no | company-administrator | parties/parties.md (1) |
| `company.parties.configure` | no | company-administrator | parties/parties.md (2) |
| `company.tax.view` | no | company-administrator | parties/taxes.md (7) |
| `company.tax.configure` | no | company-administrator | parties/taxes.md (10) |
| `company.partyroles.view` | no | company-administrator | parties/party-roles.md (1) |
| `company.partyroles.configure` | no | company-administrator | parties/party-roles.md (2) |
| `company.salesreps.view` | no | company-administrator | parties/party-roles.md (1) |
| `company.salesreps.configure` | no | company-administrator | parties/party-roles.md (2) |
| `company.pricing.view` | no | company-administrator | parties/pricing.md (7) |
| `company.pricing.configure` | no | company-administrator | parties/pricing.md (10) |
| `company.pricing.override` | yes | company-administrator | parties/pricing.md (1) |
| `company.commercialdocs.view` | no | company-administrator, commercial-approver, commercial-document-closer | commercial/commercial-documents.md (7) |
| `company.commercialdocs.create` | no | company-administrator | commercial/commercial-documents.md (2) |
| `company.commercialdocs.update` | no | company-administrator | commercial/commercial-documents.md (2) |
| `company.commercialdocs.submit` | no | company-administrator | commercial/commercial-documents.md (2) |
| `company.commercialdocs.approve` | yes | commercial-approver | commercial/commercial-documents.md (2) |
| `company.commercialdocs.cancel` | no | company-administrator | commercial/commercial-documents.md (1) |
| `company.commercialdocs.close` | no | commercial-document-closer | commercial/commercial-documents.md (1) |
| `company.commercialdocs.flow` | no | sales-clerk | none documented |
| `company.attachments.view` | no | company-administrator | company/attachments.md (2) |
| `company.attachments.upload` | no | company-administrator | company/attachments.md (1) |
| `company.attachments.delete` | no | company-administrator | company/attachments.md (1) |
| `company.attachmentssensitive.view` | yes | company-administrator | company/attachments.md (1) |
| `company.attachmentssensitive.upload` | yes | company-administrator | company/attachments.md (5) |
| `company.attachmentquota.configure` | yes | attachment-quota-administrator | none documented |
| `company.attachmentretention.view` | yes | company-administrator, retention-approver | company/attachment-retention.md (3) |
| `company.attachmentretention.configure` | yes | company-administrator | company/attachment-retention.md (1) |
| `company.attachmentretention.hold` | yes | company-administrator | company/attachment-retention.md (1) |
| `company.attachmentretention.approve` | yes | retention-approver | company/attachment-retention.md (3) |
| `company.attachmentretention.execute` | yes | company-administrator | none documented |
| `company.cashaccounts.view` | no | cash-account-manager, cash-account-sensitive-viewer | cash/cash-accounts.md (3), ledger/reports.md (1) |
| `company.cashaccounts.create` | no | cash-account-manager | cash/cash-accounts.md (2) |
| `company.cashaccounts.update` | yes | cash-account-manager | cash/cash-accounts.md (3) |
| `company.cashaccounts.activate` | yes | cash-account-manager | cash/cash-accounts.md (2) |
| `company.cashaccountssensitive.view` | yes | cash-account-sensitive-viewer | cash/cash-accounts.md (1) |
| `company.cashvouchers.view` | no | cash-approver | cash/cash-vouchers.md (2) |
| `company.cashvouchers.create` | no | cashier | cash/cash-vouchers.md (1) |
| `company.cashvouchers.update` | yes | cashier | cash/cash-vouchers.md (1) |
| `company.cashvouchers.submit` | no | cashier | cash/cash-vouchers.md (1) |
| `company.cashvouchers.approve` | yes | cash-approver | cash/cash-vouchers.md (1) |
| `company.cashvouchers.cancel` | no | cashier | cash/cash-vouchers.md (1) |
| `company.cashvouchers.reverse` | yes | cash-approver | cash/cash-vouchers.md (1) |
| `company.cashtransfers.view` | no | cash-approver | cash/cash-transfers.md (2) |
| `company.cashtransfers.create` | no | cashier | cash/cash-transfers.md (1) |
| `company.cashtransfers.update` | yes | cashier | cash/cash-transfers.md (1) |
| `company.cashtransfers.submit` | no | cashier | cash/cash-transfers.md (1) |
| `company.cashtransfers.approve` | yes | cash-approver | cash/cash-transfers.md (1) |
| `company.cashtransfers.cancel` | no | cashier | cash/cash-transfers.md (1) |
| `company.cashtransfers.reverse` | yes | cash-approver | cash/cash-transfers.md (1) |
| `company.purchasing.view` | no | purchasing-clerk | none documented |
| `company.purchasing.update` | yes | purchasing-clerk | none documented |
| `company.purchasing.pricing.update` | yes | purchase-pricing-manager | none documented |
| `company.sales.view` | no | sales-clerk | none documented |
| `company.sales.update` | yes | sales-clerk | none documented |
| `company.purchasemappings.view` | yes | purchase-mapping-configurer, purchase-mapping-approver | none documented |
| `company.purchasemappings.configure` | yes | purchase-mapping-configurer | none documented |
| `company.purchasemappings.approve` | yes | purchase-mapping-approver | none documented |
| `company.cheques.view` | no | cheque-clerk, cheque-controller | none documented |
| `company.cheques.register` | no | cheque-clerk | none documented |
| `company.cheques.transition` | yes | cheque-controller | none documented |
| `company.receivables.view` | no | receivables-clerk | none documented |
| `company.documentreports.export` | no | receivables-clerk | none documented |
| `company.allocations.view` | no | receivables-clerk, allocation-approver | none documented |
| `company.allocations.allocate` | no | receivables-clerk | none documented |
| `company.allocations.unallocate.request` | no | receivables-clerk | none documented |
| `company.allocations.unallocate.approve` | yes | allocation-approver | none documented |
| `company.migration.analyze` | yes | migration-analyst | none documented |
| `company.migration.prepare` | yes | migration-operator | none documented |
| `company.migration.approve` | yes | migration-approver | none documented |
| `company.migration.apply` | yes | migration-operator | none documented |
| `company.migration.accept` | yes | migration-approver | none documented |
| `company.reservations.view` | no | storekeeper | none documented |
| `company.reservations.create` | no | storekeeper | none documented |
| `company.reservations.release` | no | storekeeper | none documented |
| `company.exchangerates.closing.approve` | yes | fx-approver | none documented |
| `company.backdatedposting.override` | yes | none | none documented |
| `company.migration.profile.request` | yes | migration-operator | none documented |
| `company.migration.profile.approve` | yes | migration-approver | none documented |
| `company.fxrevaluation.request` | no | fx-accountant | none documented |
| `company.fxrevaluation.approve` | yes | fx-approver | none documented |
| `company.fxclassification.configure` | yes | fx-accountant | none documented |
| `company.reportdesigner.design` | yes | report-designer | none documented |
| `company.reportdesigner.run` | yes | report-designer | none documented |
| `company.reportdesigner.share` | yes | report-designer | none documented |
| `company.flowmode.view` | yes | flow-mode-configurer, flow-mode-approver | commercial/flow-mode.md (4) |
| `company.flowmode.configure` | yes | flow-mode-configurer | commercial/flow-mode.md (4) |
| `company.flowmode.approve` | yes | flow-mode-approver | commercial/flow-mode.md (2) |
| `company.reconciliation.view` | yes | reconciliation-preparer, reconciliation-reviewer | none documented |
| `company.reconciliation.import` | yes | reconciliation-preparer | none documented |
| `company.reconciliation.match` | yes | reconciliation-preparer | none documented |
| `company.reconciliation.review` | yes | reconciliation-reviewer | none documented |
| `company.reconciliation.acknowledge` | yes | reconciliation-reviewer | none documented |
| `company.reconciliation.export` | yes | reconciliation-preparer | none documented |
| `company.recurring.view` | yes | recurring-operator | none documented |
| `company.recurring.retry` | yes | recurring-operator | none documented |
| `company.recurring.create` | yes | recurring-operator | none documented |
| `company.recurring.update` | yes | recurring-operator | none documented |
| `company.recurring.skip` | yes | recurring-operator | none documented |
| `company.printtemplates.design` | no | print-designer | none documented |
| `company.printtemplates.publish` | yes | print-publisher | none documented |
| `company.printtemplates.retire` | yes | print-publisher | none documented |
| `company.printtemplates.print` | no | print-operator | none documented |
| `company.commercialaccounting.view` | yes | commercial-accounting-configurer, commercial-accounting-approver | commercial/commercial-accounting.md (4) |
| `company.commercialaccounting.configure` | yes | commercial-accounting-configurer | commercial/commercial-accounting.md (4) |
| `company.commercialaccounting.approve` | yes | commercial-accounting-approver | commercial/commercial-accounting.md (2) |
| `company.commercialaccounting.recreate` | yes | commercial-accounting-configurer | commercial/commercial-accounting.md (1) |

## Sources
- `src/backend/Hasm.Infrastructure/Access/PermissionCatalog.cs:1-227`
