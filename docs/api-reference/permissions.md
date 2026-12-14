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
| `company.numbering` | company | view, configure | `:110` |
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
| `company.stocktracking` | company | view, configure | privileged; no preset holds either code (`:153-155`) |
| `company.stockreassignment` | company | view, create, submit, approve | privileged; no preset holds any of the four (`:156-158`) |
| `company.compensationplans` | warehouse | create, approve, execute | privileged; no preset holds a code (`:159-161`) |
| `company.stocktake` | warehouse | view, create, update, submit, approve, cancel | `:162-163` |
| `company.parties` | company | view, create, update, submit, configure | no company permission approves a shared-data proposal (`:164-167`) |
| `company.tax` | company | view, configure | `:168-169` |
| `company.partyroles` | company | view, configure | `:170` |
| `company.salesreps` | company | view, configure | `:171` |
| `company.pricing` | company | view, configure, override | `:172` |
| `company.commercialdocs` | branch | view, create, update, submit, approve, cancel, close | approve is not in the Company Administrator preset; close = the short-close action (`:173-174`) |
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
| `company.cheques` | branch | view | no preset (`:203-205`) |
| `company.receivables` | branch | view | no preset (`:206-208`) |
| `company.flowmode` | company | view, configure, approve | privileged; no preset (`:209-212`) |
| `company.reconciliation` | company | view, import, match, review, acknowledge | privileged company resource; no preset (`:213-216`) |
| `company.recurring` | company | view, retry | company-scoped; no preset (`:217-218`) |
| `company.printtemplates` | company | design, publish, retire, print | no preset; publish and retire are privileged (`:219-221`) |
| `company.commercialaccounting` | company | view, configure, approve, recreate | privileged; no preset; `recreate` is the manual re-creation of a cancelled cost-of-goods-sold reclassification journal (`:222-226`) |

## Sources
- `src/backend/Hasm.Infrastructure/Access/PermissionCatalog.cs:1-227`
